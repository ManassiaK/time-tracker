using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using TimeTracker;

/// <summary>
/// The release key and the signature installed copies check before they offer an update (CoreUpdate.cs).
///   tools.bat sign                 sign dist\version.txt as dist\version.sig (after build.bat), and check it the way the app does
///   tools.bat sign key             make the key on this PC if there is none, and print its public half
///   tools.bat sign backup <file>   write the PRIVATE key to a new file, to keep somewhere safe and offline
///   tools.bat sign restore <file>  put a backed-up key on this PC (only when it has none)
/// The private key lives in this Windows user's key store (a CSP container), never in the repository. Without it no
/// update can be published to copies that carry its public half: keep a backup.
/// </summary>
static class Sign
{
    const string Container = "TimeTrackerReleaseKey";
    const int Bits = 3072;

    static CspParameters Csp(bool mustExist)
    {
        var cp = new CspParameters(24) { KeyContainerName = Container };   // 24: PROV_RSA_AES, which signs with SHA-256
        if (mustExist) cp.Flags = CspProviderFlags.UseExistingKey;
        return cp;
    }

    /// <summary>The key on this PC, or null when there is none.</summary>
    static RSACryptoServiceProvider Existing()
    {
        try { return new RSACryptoServiceProvider(Csp(true)); }
        catch (CryptographicException) { return null; }
    }

    static int Main(string[] args)
    {
        try
        {
            string cmd = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            string file = args.Length > 2 ? args[2] : null;
            if (cmd == "key") return Key();
            if (cmd == "backup" && file != null) return Backup(file);
            if (cmd == "restore" && file != null) return Restore(file);
            if (cmd == "") return SignDist();
            Console.WriteLine("Usage: tools.bat sign [key | backup <file> | restore <file>]");
            return 1;
        }
        catch (Exception ex) { Console.WriteLine("FAILED: " + ex.Message); return 1; }
    }

    static int Key()
    {
        RSACryptoServiceProvider rsa = Existing();
        bool made = rsa == null;
        if (made) rsa = new RSACryptoServiceProvider(Bits, Csp(false));
        using (rsa)
        {
            Console.WriteLine(made ? "Made a new " + rsa.KeySize + "-bit release key on this PC." : "This PC has the release key (" + rsa.KeySize + " bits).");
            Console.WriteLine("Public half (Updates.PublicKey in src\\CoreUpdate.cs):");
            Console.WriteLine(rsa.ToXmlString(false));
            Console.WriteLine(rsa.ToXmlString(false) == Updates.PublicKey ? "It is the key built into the app." : "NOTE: it is NOT the key built into the app.");
        }
        return 0;
    }

    static int Backup(string file)
    {
        file = Path.GetFullPath(file);
        if (File.Exists(file)) throw new Exception(file + " already exists: choose a new file name.");
        using (RSACryptoServiceProvider rsa = Existing())
        {
            if (rsa == null) throw new Exception("this PC has no release key (tools.bat sign key makes one).");
            File.WriteAllText(file, rsa.ToXmlString(true), new UTF8Encoding(false));
        }
        Console.WriteLine("The PRIVATE release key is now in " + file);
        Console.WriteLine("Keep it offline (a USB stick, a password manager). Never put it in the repository, in mail or in a chat.");
        return 0;
    }

    static int Restore(string file)
    {
        using (RSACryptoServiceProvider have = Existing())
            if (have != null) throw new Exception("this PC already has a release key: it is never overwritten.");
        string xml = File.ReadAllText(file);
        using (var rsa = new RSACryptoServiceProvider(Csp(false)))
        {
            rsa.FromXmlString(xml);
            if (rsa.PublicOnly) { rsa.PersistKeyInCsp = false; throw new Exception("that file holds only the public half."); }
            Console.WriteLine("Release key restored (" + rsa.KeySize + " bits). " +
                              (rsa.ToXmlString(false) == Updates.PublicKey ? "It is the key built into the app." : "NOTE: it is NOT the key built into the app."));
        }
        return 0;
    }

    static int SignDist()
    {
        string manifest = Path.Combine("dist", "version.txt"), setup = Path.Combine("dist", "TimeTrackerSetup.exe"), sigFile = Path.Combine("dist", "version.sig");
        UpdateInfo u = Updates.Parse(File.ReadAllText(manifest));
        if (u == null) throw new Exception(manifest + " is not a version file (run build.bat first).");
        string sha;
        using (SHA256 h = SHA256.Create())
        using (FileStream fs = File.OpenRead(setup))
            sha = BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        if (sha != u.Sha256) throw new Exception(manifest + " does not describe " + setup + " (run build.bat again).");
        string sig;
        using (RSACryptoServiceProvider rsa = Existing())
        {
            if (rsa == null) throw new Exception("this PC has no release key (tools.bat sign restore <backup file>).");
            sig = Convert.ToBase64String(rsa.SignHash(Updates.SignedHash(u), CryptoConfig.MapNameToOID("SHA256")));
        }
        if (!Updates.Verify(u, sig)) throw new Exception("the key on this PC is not the one built into the app: installed copies would refuse this release.");
        File.WriteAllText(sigFile, sig + "\n", new UTF8Encoding(false));
        Console.WriteLine("Signed " + u.Version + ": " + sigFile);
        return 0;
    }
}
