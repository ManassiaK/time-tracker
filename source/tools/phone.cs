using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

/// <summary>Writes the phone view's shared fixtures: the made-up feed's plain JSON, this program's own answers for it and the QR
/// codes (tests\TestsPhoneData.cs has the data). Usage: phone.exe outDir [folder]: the folder, or outDir when none is given.</summary>
static class PhoneTool
{
    static int Main(string[] args)
    {
        string to = args.Length > 1 ? args[1] : args[0], temp = Path.Combine(Path.GetTempPath(), "tt-phone-" + Guid.NewGuid().ToString("N"));
        try
        {
            SortedDictionary<string, string> files = PhoneData.Files(temp);
            Directory.CreateDirectory(to);
            foreach (var kv in files) File.WriteAllText(Path.Combine(to, kv.Key), kv.Value, new UTF8Encoding(false));
            foreach (string f in Directory.GetFiles(to))
                if (!files.ContainsKey(Path.GetFileName(f))) Console.WriteLine("Not written by this tool, delete it by hand: " + Path.GetFileName(f));
            Console.WriteLine(files.Count + " files written to " + to);
            return 0;
        }
        finally { try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
