using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TimeTracker
{
    /// <summary>The keys and the envelope of the phone view: docs/phone/PROTOCOL.md, sections 1 and 2, which is the contract.
    /// A feed is sealed under Derive(K), the link key; a pairing code's blob is the same envelope under Derive(P), with the
    /// name "pair". The browser's side of it is docs/phone/reference/envelope.mjs, and both are tested against
    /// docs/phone/reference/vectors.json. A change here that the published page can't read needs a new version.</summary>
    public static class PhoneCrypto
    {
        static byte[] Hmac(byte[] key, params byte[][] parts)
        {
            using (var h = new HMACSHA256(key))
            {
                foreach (byte[] p in parts) h.TransformBlock(p, 0, p.Length, null, 0);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return h.Hash;
            }
        }

        // RFC 5869
        public static byte[] HkdfExtract(byte[] salt, byte[] ikm) { return Hmac(salt, ikm); }
        public static byte[] HkdfExpand(byte[] prk, byte[] info, int len)
        {
            var okm = new byte[len];
            byte[] t = new byte[0];
            int done = 0;
            for (byte i = 1; done < len; i++)
            {
                t = Hmac(prk, t, info, new[] { i });
                int n = Math.Min(t.Length, len - done);
                Buffer.BlockCopy(t, 0, okm, done, n);
                done += n;
            }
            return okm;
        }

        static readonly byte[] Magic = { (byte)'T', (byte)'T', (byte)'F', 1 };   // the last byte is the envelope's version
        static readonly byte[] Salt = Encoding.ASCII.GetBytes("TimeTracker phone feed v1");

        /// <summary>The encryption key, the key of the tag, and where it is on the relay (Hex(Id)).</summary>
        public sealed class Keys { public byte[] Enc, Mac, Id; }

        /// <summary>From the link key K (32 bytes) or a pairing code P (16 bytes).</summary>
        public static Keys Derive(byte[] root)
        {
            byte[] prk = HkdfExtract(Salt, root);
            return new Keys
            {
                Enc = HkdfExpand(prk, Encoding.ASCII.GetBytes("enc"), 32),
                Mac = HkdfExpand(prk, Encoding.ASCII.GetBytes("mac"), 32),
                Id = HkdfExpand(prk, Encoding.ASCII.GetBytes("id"), 16),
            };
        }

        /// <summary>The key that names apps in the feed. It comes from the write token W, which no phone ever gets, never from
        /// K: whoever can read the feed cannot test a guess at a program's file name.</summary>
        public static byte[] AppKey(byte[] writeToken) { return HkdfExpand(HkdfExtract(Salt, writeToken), Encoding.ASCII.GetBytes("app"), 32); }
        /// <summary>What the feed calls an app. Its stored key (an exe's file name, sometimes with a folder) stays on the PC.</summary>
        public static string AppId(byte[] appKey, string storedKey) { return Hex(Hmac(appKey, Encoding.UTF8.GetBytes(storedKey))).Substring(0, 12); }

        /// <summary>A blob's hash, as head names it: over its JSON, before gzip (gzip's bytes differ between machines).</summary>
        public static string HashOf(byte[] json)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(json)).Substring(0, 8);
        }

        public static byte[] Random(int count)
        {
            var b = new byte[count];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return b;
        }

        public static byte[] Gzip(byte[] plain)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionMode.Compress, true)) gz.Write(plain, 0, plain.Length);
                return ms.ToArray();
            }
        }

        public const int MaxPlain = 4 * 1024 * 1024;   // no blob of the feed comes near it; more is not ours

        /// <summary>Null when it unpacks to more than MaxPlain: a reader never lets a blob fill the memory.</summary>
        public static byte[] Gunzip(byte[] packed)
        {
            using (var src = new GZipStream(new MemoryStream(packed), CompressionMode.Decompress))
            using (var dst = new MemoryStream())
            {
                var buf = new byte[8192]; int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    if (dst.Length + n > MaxPlain) return null;
                    dst.Write(buf, 0, n);
                }
                return dst.ToArray();
            }
        }

        /// <summary>Seals a blob for the relay, with a new random IV every time.</summary>
        public static byte[] Seal(Keys k, string name, byte[] body) { return Seal(k, name, body, Random(16)); }

        /// <summary>With a given IV, for the test vectors only: an IV must never be used twice.
        /// envelope = Magic(4) | IV(16) | AES-256-CBC-PKCS7(body) | HMAC-SHA256(mac, Magic | nameLen(1) | name | IV | ciphertext)</summary>
        public static byte[] Seal(Keys k, string name, byte[] body, byte[] iv)
        {
            byte[] nm = Encoding.UTF8.GetBytes(name);
            if (nm.Length > 255) throw new ArgumentException("name too long");
            byte[] ct;
            using (Aes aes = NewAes(k, iv))
            using (ICryptoTransform enc = aes.CreateEncryptor()) ct = enc.TransformFinalBlock(body, 0, body.Length);
            byte[] tag = Hmac(k.Mac, Magic, new[] { (byte)nm.Length }, nm, iv, ct);
            var env = new byte[4 + 16 + ct.Length + 32];
            Buffer.BlockCopy(Magic, 0, env, 0, 4);
            Buffer.BlockCopy(iv, 0, env, 4, 16);
            Buffer.BlockCopy(ct, 0, env, 20, ct.Length);
            Buffer.BlockCopy(tag, 0, env, 20 + ct.Length, 32);
            return env;
        }

        /// <summary>The body, or null when it is not whole, not ours or not the blob of that name. The tag is checked first, in
        /// constant time: nothing is decrypted that K's holder didn't seal.</summary>
        public static byte[] Open(Keys k, string name, byte[] env)
        {
            if (env == null || env.Length < 4 + 16 + 16 + 32 || (env.Length - 52) % 16 != 0) return null;
            for (int i = 0; i < 4; i++) if (env[i] != Magic[i]) return null;
            byte[] nm = Encoding.UTF8.GetBytes(name);
            if (nm.Length > 255) return null;
            var iv = new byte[16]; Buffer.BlockCopy(env, 4, iv, 0, 16);
            var ct = new byte[env.Length - 52]; Buffer.BlockCopy(env, 20, ct, 0, ct.Length);
            byte[] tag = Hmac(k.Mac, Magic, new[] { (byte)nm.Length }, nm, iv, ct);
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= tag[i] ^ env[env.Length - 32 + i];
            if (diff != 0) return null;
            using (Aes aes = NewAes(k, iv))
            using (ICryptoTransform dec = aes.CreateDecryptor()) return dec.TransformFinalBlock(ct, 0, ct.Length);
        }

        static Aes NewAes(Keys k, byte[] iv)
        {
            Aes aes = Aes.Create();
            aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = k.Enc; aes.IV = iv;
            return aes;
        }

        public static string Hex(byte[] b) { var sb = new StringBuilder(b.Length * 2); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        public static byte[] FromHex(string s) { var b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16); return b; }
        /// <summary>RFC 4648 section 5, without padding.</summary>
        public static string B64Url(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
        public static byte[] FromB64Url(string s)
        {
            s = s.Replace('-', '+').Replace('_', '/');
            while (s.Length % 4 != 0) s += "=";
            return Convert.FromBase64String(s);
        }
    }
}
