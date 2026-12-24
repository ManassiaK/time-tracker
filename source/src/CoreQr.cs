using System;
using System.Collections.Generic;
using System.Text;

namespace TimeTracker
{
    /// <summary>A QR code (ISO/IEC 18004) as a matrix, for the phone view's pairing link: byte mode, error correction M,
    /// versions 1 to 10 (up to 213 bytes). No quiet zone: whoever paints it leaves four light modules around it.</summary>
    public static class Qr
    {
        const int MaxVersion = 10;
        // error correction M, versions 1 to 10
        static readonly int[] Codewords = { 26, 44, 70, 100, 134, 172, 196, 242, 292, 346 };   // data and correction together
        static readonly int[] Blocks = { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
        static readonly int[] Correction = { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };          // in each block

        /// <summary>The smallest code that holds the text, dark modules true, as [row, column]; with the mask the standard's
        /// penalty rules like best. Throws for a text that is too long.</summary>
        public static bool[,] Encode(string text)
        {
            bool[,] best = null;
            int least = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] m = Encode(text, mask);
                int p = Penalty(m);
                if (p < least) { least = p; best = m; }
            }
            return best;
        }

        /// <summary>With a given mask (0 to 7).</summary>
        public static bool[,] Encode(string text, int mask)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int version = 1;
            while (version <= MaxVersion && 4 + LengthBits(version) + 8 * bytes.Length > 8 * DataCodewords(version)) version++;
            if (version > MaxVersion) throw new ArgumentException("Too long for a QR code: " + bytes.Length + " bytes.");

            int size = 17 + 4 * version;
            var dark = new bool[size, size];
            var taken = new bool[size, size];   // everything but the data: patterns, format, version
            Patterns(dark, taken, version);
            Format(dark, taken, mask);
            Place(dark, taken, Interleave(Data(bytes, version), version), mask);
            return dark;
        }

        static int LengthBits(int version) { return version < 10 ? 8 : 16; }
        static int DataCodewords(int version) { return Codewords[version - 1] - Blocks[version - 1] * Correction[version - 1]; }

        // ---- the bits: mode, length, the bytes, a terminator, then the standard's two padding bytes in turn
        static byte[] Data(byte[] bytes, int version)
        {
            var data = new byte[DataCodewords(version)];
            int at = 0;
            Put(data, ref at, 4, 4);   // byte mode
            Put(data, ref at, bytes.Length, LengthBits(version));
            foreach (byte b in bytes) Put(data, ref at, b, 8);
            at += Math.Min(4, 8 * data.Length - at);   // the terminator, cut short when the code is full
            at = (at + 7) / 8;
            for (bool first = true; at < data.Length; first = !first) data[at++] = (byte)(first ? 0xEC : 0x11);
            return data;
        }

        static void Put(byte[] to, ref int at, int value, int bits)
        {
            for (int i = bits - 1; i >= 0; i--, at++)
                if ((value >> i & 1) != 0) to[at / 8] |= (byte)(0x80 >> at % 8);
        }

        // ---- the correction: each block of the data gets its Reed-Solomon codewords, and the blocks are dealt out in turn
        static byte[] Interleave(byte[] data, int version)
        {
            int blocks = Blocks[version - 1], ecc = Correction[version - 1], small = data.Length / blocks, big = data.Length % blocks;
            byte[] generator = Generator(ecc);
            var parts = new List<byte[]>();
            var checks = new List<byte[]>();
            for (int b = 0, at = 0; b < blocks; b++)
            {
                var part = new byte[small + (b >= blocks - big ? 1 : 0)];   // the longer blocks come last
                Buffer.BlockCopy(data, at, part, 0, part.Length);
                at += part.Length;
                parts.Add(part);
                checks.Add(Remainder(part, generator));
            }
            var all = new List<byte>(Codewords[version - 1]);
            for (int i = 0; i <= small; i++) foreach (byte[] p in parts) if (i < p.Length) all.Add(p[i]);
            for (int i = 0; i < ecc; i++) foreach (byte[] c in checks) all.Add(c[i]);
            return all.ToArray();
        }

        static int Times(int a, int b)   // in GF(256) modulo x^8 + x^4 + x^3 + x^2 + 1
        {
            int r = 0;
            for (; b != 0; b >>= 1)
            {
                if ((b & 1) != 0) r ^= a;
                a <<= 1;
                if (a > 255) a ^= 0x11D;
            }
            return r;
        }

        static byte[] Generator(int degree)   // (x - 2^0)(x - 2^1)...: the coefficients after the leading 1, highest first
        {
            var g = new byte[degree];
            g[degree - 1] = 1;
            for (int i = 0, root = 1; i < degree; i++, root = Times(root, 2))
                for (int j = 0; j < degree; j++)
                    g[j] = (byte)(Times(g[j], root) ^ (j + 1 < degree ? g[j + 1] : 0));
            return g;
        }

        static byte[] Remainder(byte[] data, byte[] generator)
        {
            var r = new byte[generator.Length];
            foreach (byte b in data)
            {
                int lead = b ^ r[0];
                Buffer.BlockCopy(r, 1, r, 0, r.Length - 1);
                r[r.Length - 1] = 0;
                for (int i = 0; i < r.Length; i++) r[i] ^= (byte)Times(generator[i], lead);
            }
            return r;
        }

        // ---- the picture
        static void Set(bool[,] dark, bool[,] taken, int row, int col, bool on) { dark[row, col] = on; taken[row, col] = true; }

        static void Patterns(bool[,] dark, bool[,] taken, int version)
        {
            int size = dark.GetLength(0);
            for (int i = 0; i < size; i++) { Set(dark, taken, 6, i, i % 2 == 0); Set(dark, taken, i, 6, i % 2 == 0); }   // timing

            // three finders, each with the light line that sets it apart
            foreach (int[] c in new[] { new[] { 3, 3 }, new[] { 3, size - 4 }, new[] { size - 4, 3 } })
                for (int r = -4; r <= 4; r++)
                    for (int q = -4; q <= 4; q++)
                    {
                        int row = c[0] + r, col = c[1] + q, ring = Math.Max(Math.Abs(r), Math.Abs(q));
                        if (row >= 0 && col >= 0 && row < size && col < size) Set(dark, taken, row, col, ring != 2 && ring != 4);
                    }

            // alignment: on a grid of 6, the far edge and, from version 7, the middle, but not under a finder
            var grid = new List<int>();
            if (version > 1) grid.Add(6);
            if (version > 6) grid.Add((size - 1) / 2);
            if (version > 1) grid.Add(size - 7);
            foreach (int cr in grid)
                foreach (int cc in grid)
                {
                    if (cr == 6 && cc == 6 || cr == 6 && cc == size - 7 || cr == size - 7 && cc == 6) continue;
                    for (int r = -2; r <= 2; r++)
                        for (int q = -2; q <= 2; q++) Set(dark, taken, cr + r, cc + q, Math.Max(Math.Abs(r), Math.Abs(q)) != 1);
                }

            if (version < 7) return;
            int bits = version << 12 | Bch(version, 12, 0x1F25);
            for (int i = 0; i < 18; i++)
            {
                bool on = (bits >> i & 1) != 0;
                Set(dark, taken, i / 3, size - 11 + i % 3, on);
                Set(dark, taken, size - 11 + i % 3, i / 3, on);
            }
        }

        static int Bch(int value, int bits, int generator)   // the remainder of value * 2^bits
        {
            int r = value << bits;
            for (int i = 30; i >= bits; i--) if ((r >> i & 1) != 0) r ^= generator << (i - bits);
            return r;
        }

        // the correction level (M is 0) and the mask, twice, and the one module that is always dark
        static void Format(bool[,] dark, bool[,] taken, int mask)
        {
            int size = dark.GetLength(0), bits = (mask << 10 | Bch(mask, 10, 0x537)) ^ 0x5412;
            for (int i = 0; i < 15; i++)
            {
                bool on = (bits >> i & 1) != 0;
                // down column 8 past the timing line, then left along row 8
                if (i < 8) Set(dark, taken, i < 6 ? i : i + 1, 8, on);
                else Set(dark, taken, 8, i == 8 ? 7 : 14 - i, on);
                // the other copy: row 8 from the right edge, then column 8 down to the bottom
                if (i < 8) Set(dark, taken, 8, size - 1 - i, on);
                else Set(dark, taken, size - 15 + i, 8, on);
            }
            Set(dark, taken, size - 8, 8, true);
        }

        // the codewords, in pairs of columns from the right, up and down in turn, past the timing column
        static void Place(bool[,] dark, bool[,] taken, byte[] codewords, int mask)
        {
            int size = dark.GetLength(0), at = 0;
            bool up = true;
            for (int right = size - 1; right > 0; right -= 2, up = !up)
            {
                if (right == 6) right--;
                for (int i = 0; i < size; i++)
                    for (int col = right; col > right - 2; col--)
                    {
                        int row = up ? size - 1 - i : i;
                        if (taken[row, col]) continue;
                        bool on = at < 8 * codewords.Length && (codewords[at / 8] >> (7 - at % 8) & 1) != 0;   // a few modules may be left over: light
                        at++;
                        dark[row, col] = on != Masked(mask, row, col);
                    }
            }
        }

        static bool Masked(int mask, int row, int col)
        {
            switch (mask)
            {
                case 0: return (row + col) % 2 == 0;
                case 1: return row % 2 == 0;
                case 2: return col % 3 == 0;
                case 3: return (row + col) % 3 == 0;
                case 4: return (row / 2 + col / 3) % 2 == 0;
                case 5: return row * col % 2 + row * col % 3 == 0;
                case 6: return (row * col % 2 + row * col % 3) % 2 == 0;
                case 7: return ((row + col) % 2 + row * col % 3) % 2 == 0;
                default: throw new ArgumentOutOfRangeException("mask");
            }
        }

        /// <summary>How hard a code is to read, by the standard's four rules: long runs of one colour, blocks of 2 x 2, what looks
        /// like a finder, and too much dark or light. The lowest wins.</summary>
        public static int Penalty(bool[,] m)
        {
            int size = m.GetLength(0), p = 0, dark = 0;
            for (int turn = 0; turn < 2; turn++)
                for (int line = 0; line < size; line++)
                {
                    int run = 0;
                    for (int i = 0; i < size; i++)
                    {
                        run = i > 0 && At(m, turn, line, i) == At(m, turn, line, i - 1) ? run + 1 : 1;
                        if (run == 5) p += 3; else if (run > 5) p++;
                        if (IsFinder(m, turn, line, i)) p += 40;
                    }
                }
            for (int row = 0; row < size; row++)
                for (int col = 0; col < size; col++)
                {
                    if (m[row, col]) dark++;
                    if (row > 0 && col > 0 && m[row, col] == m[row - 1, col] && m[row, col] == m[row, col - 1] && m[row, col] == m[row - 1, col - 1]) p += 3;
                }
            return p + 10 * (Math.Abs(20 * dark - 10 * size * size) / (size * size));
        }

        static bool At(bool[,] m, int turn, int line, int i)   // light outside: the quiet zone
        {
            return i >= 0 && i < m.GetLength(0) && (turn == 0 ? m[line, i] : m[i, line]);
        }

        // dark, light, three dark, light, dark, with four light ones on one side
        static bool IsFinder(bool[,] m, int turn, int line, int i)
        {
            for (int k = 0; k < 7; k++) if (At(m, turn, line, i + k) != (k != 1 && k != 5)) return false;
            bool before = true, after = true;
            for (int k = 1; k <= 4; k++)
            {
                if (At(m, turn, line, i - k)) before = false;
                if (At(m, turn, line, i + 6 + k)) after = false;
            }
            return before || after;
        }
    }
}
