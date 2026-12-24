using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TimeTracker;

/// <summary>The phone view (docs/phone/PROTOCOL.md, the contract): the envelope.</summary>
static partial class T
{
    /// <summary>The repository's top folder: tests.exe runs from source\build.</summary>
    static string RepoTop() { return Path.GetFullPath(Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."), "..")); }

    /// <summary>A small JSON reader for the tests (the app has none): objects as Dictionary, arrays as List, numbers as double.
    /// It is strict, because it also reads what the app writes by hand: anything that isn't JSON throws.</summary>
    sealed class Json
    {
        readonly string _s; int _i;
        Json(string s) { _s = s; }

        public static object Parse(string s)
        {
            var j = new Json(s);
            object v = j.Value();
            j.Space();
            if (j._i != s.Length) throw j.Bad("something after the end");
            return v;
        }

        FormatException Bad(string what) { return new FormatException("JSON at " + _i + ": " + what); }
        void Space() { while (_i < _s.Length && " \t\r\n".IndexOf(_s[_i]) >= 0) _i++; }
        char Peek() { if (_i >= _s.Length) throw Bad("cut off"); return _s[_i]; }
        void Take(string word) { if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Bad("expected " + word); _i += word.Length; }

        object Value()
        {
            Space();
            char c = Peek();
            if (c == '{')
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                _i++; Space();
                if (Peek() == '}') { _i++; return o; }
                for (;;)
                {
                    Space();
                    string key = Text();
                    Space(); Take(":");
                    if (o.ContainsKey(key)) throw Bad("the key " + key + " twice");
                    o[key] = Value();
                    Space();
                    if (Peek() == '}') { _i++; return o; }
                    Take(",");
                }
            }
            if (c == '[')
            {
                var a = new List<object>();
                _i++; Space();
                if (Peek() == ']') { _i++; return a; }
                for (;;)
                {
                    a.Add(Value());
                    Space();
                    if (Peek() == ']') { _i++; return a; }
                    Take(",");
                }
            }
            if (c == '"') return Text();
            if (c == 't') { Take("true"); return true; }
            if (c == 'f') { Take("false"); return false; }
            if (c == 'n') { Take("null"); return null; }
            var m = System.Text.RegularExpressions.Regex.Match(_s.Substring(_i, Math.Min(40, _s.Length - _i)), @"^-?(0|[1-9]\d*)(\.\d+)?([eE][+-]?\d+)?");
            if (!m.Success) throw Bad("no value");
            _i += m.Length;
            return double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        string Text()
        {
            Take("\"");
            var sb = new StringBuilder();
            for (;;)
            {
                char c = Peek(); _i++;
                if (c == '"') return sb.ToString();
                if (c < ' ') throw Bad("a control character in a text");
                if (c != '\\') { sb.Append(c); continue; }
                c = Peek(); _i++;
                if (c == 'u')
                {
                    if (_i + 4 > _s.Length) throw Bad("cut off");
                    sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                    _i += 4;
                    continue;
                }
                int at = "\"\\/bfnrt".IndexOf(c);
                if (at < 0) throw Bad("an escape that isn't one");
                sb.Append("\"\\/\b\f\n\r\t"[at]);
            }
        }
    }

    static Dictionary<string, object> Obj(object o, params string[] path)
    {
        foreach (string p in path) o = ((Dictionary<string, object>)o)[p];
        return (Dictionary<string, object>)o;
    }
    static string Str(object o, params string[] path)
    {
        foreach (string p in path) o = ((Dictionary<string, object>)o)[p];
        return (string)o;
    }

    /// <summary>docs/phone/reference/vectors.json, or null when the tests run without the docs.</summary>
    static Dictionary<string, object> PhoneVectors()
    {
        string file = Path.Combine(RepoTop(), Path.Combine(Path.Combine("docs", "phone"), Path.Combine("reference", "vectors.json")));
        return File.Exists(file) ? Obj(Json.Parse(File.ReadAllText(file, Encoding.UTF8))) : null;
    }

    /// <summary>The keys and the envelope against the vectors both sides share (the browser's side: envelope.mjs).</summary>
    static void TestPhoneCrypto()
    {
        Dictionary<string, object> v = PhoneVectors();
        if (v == null) { Console.WriteLine("(docs/phone not found next to the tests: the phone vectors are skipped)"); return; }

        // the keys: K gives enc, mac and the id; the app key comes from the write token, never from K
        byte[] key = PhoneCrypto.FromB64Url(Str(v, "key")), token = PhoneCrypto.FromB64Url(Str(v, "token"));
        Eq(Str(v, "key"), PhoneCrypto.B64Url(key), "phone: base64url there and back");
        PhoneCrypto.Keys k = PhoneCrypto.Derive(key);
        Eq(Str(v, "enc"), PhoneCrypto.Hex(k.Enc), "phone: the encryption key out of the link key");
        Eq(Str(v, "mac"), PhoneCrypto.Hex(k.Mac), "phone: the tag's key out of the link key");
        Eq(Str(v, "id"), PhoneCrypto.Hex(k.Id), "phone: the feed's id out of the link key");
        byte[] app = PhoneCrypto.AppKey(token);
        Eq(Str(v, "app"), PhoneCrypto.Hex(app), "phone: the app key out of the write token");
        Check(PhoneCrypto.Hex(PhoneCrypto.AppKey(key)) != Str(v, "app"), "phone: the link key does not give the app key");
        int ids = 0;
        foreach (KeyValuePair<string, object> a in Obj(v, "appIds"))
            if (a.Key != "about") { ids++; Eq((string)a.Value, PhoneCrypto.AppId(app, a.Key), "phone: the id of " + a.Key); }
        Eq(3, ids, "phone: every app id of the vectors was looked at");
        Eq("278b6469215e", PhoneCrypto.AppId(app, "code.exe"), "phone: the id the docs give for code.exe");

        // RFC 5869, the case the vectors carry
        Dictionary<string, object> h = Obj(v, "hkdf");
        byte[] prk = PhoneCrypto.HkdfExtract(PhoneCrypto.FromHex(Str(h, "salt")), PhoneCrypto.FromHex(Str(h, "ikm")));
        Eq(Str(h, "okm"), PhoneCrypto.Hex(PhoneCrypto.HkdfExpand(prk, PhoneCrypto.FromHex(Str(h, "info")), Str(h, "okm").Length / 2)), "phone: HKDF as RFC 5869 has it");

        // sealing: byte for byte with a given IV; a new IV every time without one
        byte[] body = Encoding.UTF8.GetBytes(Str(v, "seal", "body"));
        Eq(Str(v, "seal", "envelope"), PhoneCrypto.Hex(PhoneCrypto.Seal(k, Str(v, "seal", "name"), body, PhoneCrypto.FromHex(Str(v, "seal", "iv")))), "phone: the sealed bytes");
        byte[] one = PhoneCrypto.Seal(k, "head", body), two = PhoneCrypto.Seal(k, "head", body);
        Check(PhoneCrypto.Hex(one) != PhoneCrypto.Hex(two), "phone: sealing the same thing twice gives other bytes (a new IV)");
        Eq(PhoneCrypto.Hex(body), PhoneCrypto.Hex(PhoneCrypto.Open(k, "head", one)), "phone: and it opens again");

        // opening: a blob from each side, down to the JSON and its hash
        foreach (string from in new[] { "open", "openFromBrowser" })
        {
            byte[] json = Unsealed(k, Str(v, from, "name"), PhoneCrypto.FromHex(Str(v, from, "envelope")));
            Eq(Str(v, from, "json"), json == null ? null : Encoding.UTF8.GetString(json), "phone: the blob opens (" + from + ")");
            if (from == "open" && json != null) Eq(Str(v, from, "hash"), PhoneCrypto.HashOf(json), "phone: the blob's hash");
        }

        // refused: what the vectors name, and every other way to be wrong
        int refused = 0;
        foreach (KeyValuePair<string, object> r in Obj(v, "refuse"))
            if (r.Key != "about") { refused++; Check(PhoneCrypto.Open(k, Str(r.Value, "name"), PhoneCrypto.FromHex(Str(r.Value, "envelope"))) == null, "phone: refused: " + r.Key); }
        Eq(3, refused, "phone: every refusal of the vectors was looked at");
        Check(PhoneCrypto.Open(k, "head", null) == null && PhoneCrypto.Open(k, "head", new byte[0]) == null && PhoneCrypto.Open(k, "head", new byte[67]) == null, "phone: nothing, or too little, is refused");
        for (int i = 0; i < one.Length; i++)
        {
            var bad = (byte[])one.Clone();
            bad[i] ^= 1;
            if (PhoneCrypto.Open(k, "head", bad) != null) { Check(false, "phone: a flipped bit in byte " + i + " is refused"); break; }
            if (i == one.Length - 1) Check(true, "phone: a flipped bit is refused wherever it is");
        }

        // a pairing code: its own keys, its own blob, and nothing that the link key opens
        PhoneCrypto.Keys p = PhoneCrypto.Derive(PhoneCrypto.FromB64Url(Str(v, "pair", "code")));
        Eq(Str(v, "pair", "enc"), PhoneCrypto.Hex(p.Enc), "phone: the code's encryption key");
        Eq(Str(v, "pair", "mac"), PhoneCrypto.Hex(p.Mac), "phone: the code's tag key");
        Eq(Str(v, "pair", "id"), PhoneCrypto.Hex(p.Id), "phone: the code's id");
        byte[] pair = PhoneCrypto.FromHex(Str(v, "pair", "envelope")), opened = Unsealed(p, "pair", pair);
        Eq(Str(v, "pair", "json"), opened == null ? null : Encoding.UTF8.GetString(opened), "phone: the code opens its blob");
        if (opened != null) Eq(Str(v, "key"), Str(Json.Parse(Encoding.UTF8.GetString(opened)), "k"), "phone: which holds the link key");
        Check(PhoneCrypto.Open(k, "pair", pair) == null, "phone: the link key does not open a code's blob");
        string link = Str(v, "pair", "link");
        Check(link.EndsWith("#p=" + Str(v, "pair", "code"), StringComparison.Ordinal) && link.Length == 70, "phone: the pairing link carries the code and is 70 characters long");

        // unpacking stops at 4 MB
        byte[] most = PhoneCrypto.Gunzip(PhoneCrypto.Gzip(new byte[PhoneCrypto.MaxPlain]));
        Check(most != null && most.Length == PhoneCrypto.MaxPlain, "phone: exactly the most a blob may unpack to");
        Check(PhoneCrypto.Gunzip(PhoneCrypto.Gzip(new byte[PhoneCrypto.MaxPlain + 1])) == null, "phone: one byte more is refused");
    }

    static byte[] Unsealed(PhoneCrypto.Keys k, string name, byte[] envelope)
    {
        byte[] body = PhoneCrypto.Open(k, name, envelope);
        return body == null ? null : PhoneCrypto.Gunzip(body);
    }
}
