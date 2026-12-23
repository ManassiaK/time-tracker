using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

// The keys and the envelope of docs/phone/PROTOCOL.md (sections 1 and 2), as they were run against the browser side
// (envelope.mjs). C# 5 only; references mscorlib, System and System.Core, so it fits a Core file. Not part of any build:
// a reference for PLAN-DESKTOP.md, which moves it into src\CorePhoneCrypto.cs.
// A feed is sealed under Derive(K). A pairing code's blob is the same envelope under Derive(P), with the name "pair".
public static class PhoneCrypto
{
    public static byte[] Hmac(byte[] key, params byte[][] parts)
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

    public static readonly byte[] Magic = { (byte)'T', (byte)'T', (byte)'F', 1 };
    static readonly byte[] Salt = Encoding.ASCII.GetBytes("TimeTracker phone feed v1");

    public sealed class Keys { public byte[] Enc, Mac, Id; }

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

    // What the feed calls an app: never its stored key (an exe's file name, sometimes with a folder), which stays on the PC.
    // Its key comes from the write token W, which no phone ever gets: whoever can read the feed cannot test a guess at a name.
    public static byte[] AppKey(byte[] writeToken) { return HkdfExpand(HkdfExtract(Salt, writeToken), Encoding.ASCII.GetBytes("app"), 32); }
    public static string AppId(byte[] appKey, string storedKey) { return Hex(Hmac(appKey, Encoding.UTF8.GetBytes(storedKey))).Substring(0, 12); }

    public static byte[] Gzip(byte[] plain)
    {
        using (var ms = new MemoryStream())
        {
            using (var gz = new GZipStream(ms, CompressionMode.Compress, true)) gz.Write(plain, 0, plain.Length);
            return ms.ToArray();
        }
    }

    public const int MaxPlain = 4 * 1024 * 1024;   // no blob of the feed comes near it; more is not ours

    // Null when it unpacks to more than MaxPlain: a reader never lets a blob fill the memory.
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

    // envelope = Magic(4) | IV(16) | AES-256-CBC-PKCS7(body) | HMAC-SHA256(mac, Magic | nameLen(1) | name | IV | ciphertext)
    public static byte[] Seal(Keys k, string name, byte[] body, byte[] iv)
    {
        byte[] ct;
        using (Aes aes = Aes.Create())
        {
            aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = k.Enc; aes.IV = iv;
            using (ICryptoTransform enc = aes.CreateEncryptor()) ct = enc.TransformFinalBlock(body, 0, body.Length);
        }
        byte[] nm = Encoding.UTF8.GetBytes(name);
        if (nm.Length > 255) throw new ArgumentException("name too long");
        byte[] tag = Hmac(k.Mac, Magic, new[] { (byte)nm.Length }, nm, iv, ct);
        var env = new byte[4 + 16 + ct.Length + 32];
        Buffer.BlockCopy(Magic, 0, env, 0, 4);
        Buffer.BlockCopy(iv, 0, env, 4, 16);
        Buffer.BlockCopy(ct, 0, env, 20, ct.Length);
        Buffer.BlockCopy(tag, 0, env, 20 + ct.Length, 32);
        return env;
    }

    public static byte[] Open(Keys k, string name, byte[] env)
    {
        if (env == null || env.Length < 4 + 16 + 16 + 32 || (env.Length - 52) % 16 != 0) return null;
        for (int i = 0; i < 4; i++) if (env[i] != Magic[i]) return null;
        var iv = new byte[16]; Buffer.BlockCopy(env, 4, iv, 0, 16);
        var ct = new byte[env.Length - 52]; Buffer.BlockCopy(env, 20, ct, 0, ct.Length);
        byte[] nm = Encoding.UTF8.GetBytes(name);
        byte[] tag = Hmac(k.Mac, Magic, new[] { (byte)nm.Length }, nm, iv, ct);
        int diff = 0;
        for (int i = 0; i < 32; i++) diff |= tag[i] ^ env[env.Length - 32 + i];
        if (diff != 0) return null;
        using (Aes aes = Aes.Create())
        {
            aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = k.Enc; aes.IV = iv;
            using (ICryptoTransform dec = aes.CreateDecryptor()) return dec.TransformFinalBlock(ct, 0, ct.Length);
        }
    }

    public static string Hex(byte[] b) { var sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
    public static byte[] FromHex(string s) { var b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16); return b; }
    public static string B64Url(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
    public static byte[] FromB64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        while (s.Length % 4 != 0) s += "=";
        return Convert.FromBase64String(s);
    }
}
