// RpfPack — reads and writes GTA V RPF7 archives (OPEN encryption, i.e. not encrypted), the format of
// single-player DLC packs (dlc.rpf). Used to turn FiveM map resources (a "stream" folder) into a
// story-mode add-on pack.
//
//   RpfPack inspect <file.rpf>                 list every entry (nested archives included)
//   RpfPack build <folder> <out.rpf>           pack a folder; sub-folders named *.rpf become nested archives
//   RpfPack extract <file.rpf> <folder>        unpack (nested archives become folders named *.rpf)
//
// Format notes (RPF7): 16-byte header (magic 'RPF7', entry count, names length, encryption),
// 16-byte entries, then the names table, then data in 512-byte blocks.
// Directory entry : nameOffset, 0x7FFFFF00, first child index, child count.
// Binary file     : u64 [name:16][compressed size:24, 0 = stored][block offset:24], u32 size, u32 encrypted.
// Resource file   : same u64 with 0x800000 set in the offset, then u32 system flags, u32 graphics flags;
//                   its data is the whole RSC7 file (16-byte header included).

using System.Text;

static class Program
{
    const uint Magic = 0x52504637, Open = 0x4E45504F, DirMark = 0x7FFFFF00, Rsc7 = 0x37435352;

    class Node
    {
        public string Name;
        public bool IsDir;
        public List<Node> Children = new List<Node>();
        public byte[] Data;          // files
        public bool Resource;
        public uint SysFlags, GfxFlags;
        public uint StoredSize, UncompressedSize; // binary files as read
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 2 && args[0] == "inspect") { Inspect(File.ReadAllBytes(args[1]), Path.GetFileName(args[1]), ""); return 0; }
            if (args.Length >= 3 && args[0] == "build") { File.WriteAllBytes(args[2], Write(FromFolder(args[1], ""))); Console.WriteLine("écrit " + args[2]); return 0; }
            if (args.Length >= 3 && args[0] == "extract") { ToFolder(Read(File.ReadAllBytes(args[1])), args[2]); return 0; }
            Console.WriteLine("usage: inspect <rpf> | build <folder> <out.rpf> | extract <rpf> <folder>");
            return 1;
        }
        catch (Exception e) { Console.WriteLine("ERREUR: " + e.Message); return 2; }
    }

    // ---------- reading ----------

    static Node Read(byte[] rpf)
    {
        if (BitConverter.ToUInt32(rpf, 0) != Magic) throw new Exception("pas une archive RPF7");
        uint count = BitConverter.ToUInt32(rpf, 4), namesLen = BitConverter.ToUInt32(rpf, 8), enc = BitConverter.ToUInt32(rpf, 12);
        if (enc != Open && enc != 0) throw new Exception("archive chiffrée (" + enc.ToString("X") + ")");
        int namesStart = 16 + (int)count * 16;
        var nodes = new Node[count];
        var dirInfo = new Dictionary<int, (uint first, uint n)>();
        for (int i = 0; i < count; i++)
        {
            int o = 16 + i * 16;
            uint w0 = BitConverter.ToUInt32(rpf, o), w1 = BitConverter.ToUInt32(rpf, o + 4);
            var n = new Node();
            if (w1 == DirMark)
            {
                n.IsDir = true;
                n.Name = Name(rpf, namesStart + (int)w0);
                dirInfo[i] = (BitConverter.ToUInt32(rpf, o + 8), BitConverter.ToUInt32(rpf, o + 12));
            }
            else
            {
                ulong lo = BitConverter.ToUInt64(rpf, o);
                n.Name = Name(rpf, namesStart + (int)(lo & 0xFFFF));
                uint size = (uint)((lo >> 16) & 0xFFFFFF);
                uint offRaw = (uint)((lo >> 40) & 0xFFFFFF);
                long off = (long)(offRaw & 0x7FFFFF) * 512;
                n.Resource = (offRaw & 0x800000) != 0;
                if (n.Resource)
                {
                    n.SysFlags = BitConverter.ToUInt32(rpf, o + 8);
                    n.GfxFlags = BitConverter.ToUInt32(rpf, o + 12);
                    // 16 MB and more: the real size is spread over bytes 7, 14, 5 and 2 of the stored header
                    if (size == 0xFFFFFF) size = (uint)(rpf[off + 7] | rpf[off + 14] << 8 | rpf[off + 5] << 16 | rpf[off + 2] << 24);
                    n.Data = Slice(rpf, off, size);
                    // give the file back its normal RSC7 header (the big-file trick overwrites parts of it)
                    uint version = ((n.SysFlags >> 28) & 0xF) << 4 | ((n.GfxFlags >> 28) & 0xF);
                    BitConverter.GetBytes(Rsc7).CopyTo(n.Data, 0);
                    BitConverter.GetBytes(version).CopyTo(n.Data, 4);
                    BitConverter.GetBytes(n.SysFlags).CopyTo(n.Data, 8);
                    BitConverter.GetBytes(n.GfxFlags).CopyTo(n.Data, 12);
                }
                else
                {
                    n.StoredSize = size;
                    n.UncompressedSize = BitConverter.ToUInt32(rpf, o + 8);
                    if (BitConverter.ToUInt32(rpf, o + 12) != 0) throw new Exception(n.Name + " : fichier chiffré");
                    uint len = size > 0 ? size : n.UncompressedSize;
                    byte[] raw = Slice(rpf, off, len);
                    n.Data = size > 0 ? Inflate(raw) : raw;
                }
            }
            nodes[i] = n;
        }
        foreach (var kv in dirInfo)
            for (uint c = 0; c < kv.Value.n; c++) nodes[kv.Key].Children.Add(nodes[kv.Value.first + c]);
        return nodes[0];
    }

    static string Name(byte[] b, int p) { int e = p; while (b[e] != 0) e++; return Encoding.ASCII.GetString(b, p, e - p); }
    static byte[] Slice(byte[] b, long off, long len) { var r = new byte[len]; Array.Copy(b, off, r, 0, len); return r; }
    static byte[] Inflate(byte[] d)
    {
        using var ms = new MemoryStream(d);
        using var ds = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress);
        using var o = new MemoryStream(); ds.CopyTo(o); return o.ToArray();
    }

    static void Inspect(byte[] rpf, string label, string indent)
    {
        Node root = Read(rpf);
        Console.WriteLine(indent + label + "  (" + rpf.Length + " octets)");
        Dump(root, indent + "  ", "");
    }

    static void Dump(Node d, string indent, string path)
    {
        foreach (Node c in d.Children)
        {
            string p = path + "/" + c.Name;
            if (c.IsDir) { Console.WriteLine(indent + p + "/"); Dump(c, indent, p); continue; }
            if (c.Resource)
            {
                bool hdr = c.Data.Length >= 16 && BitConverter.ToUInt32(c.Data, 0) == Rsc7;
                bool same = hdr && BitConverter.ToUInt32(c.Data, 8) == c.SysFlags && BitConverter.ToUInt32(c.Data, 12) == c.GfxFlags;
                Console.WriteLine(indent + p + "  [ressource " + c.Data.Length + " o, RSC7 " + (hdr ? "oui" : "NON") + ", drapeaux " + (same ? "cohérents" : "DIFFÉRENTS") + "]");
            }
            else if (c.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) Inspect(c.Data, p, indent + "  ");
            else Console.WriteLine(indent + p + "  [" + c.Data.Length + " o" + (c.StoredSize > 0 ? ", compressé" : "") + "]");
        }
    }

    static void ToFolder(Node d, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (Node c in d.Children)
        {
            string p = Path.Combine(folder, c.Name);
            if (c.IsDir) ToFolder(c, p);
            else if (c.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) ToFolder(Read(c.Data), p);
            else File.WriteAllBytes(p, c.Data);
        }
    }

    // ---------- writing ----------

    static Node FromFolder(string folder, string name)
    {
        var n = new Node { Name = name.ToLowerInvariant(), IsDir = true };
        foreach (string dir in Directory.GetDirectories(folder))
        {
            string dn = Path.GetFileName(dir);
            if (dn.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
                n.Children.Add(FileNode(dn, Write(FromFolder(dir, ""))));
            else
                n.Children.Add(FromFolder(dir, dn));
        }
        foreach (string f in Directory.GetFiles(folder))
            n.Children.Add(FileNode(Path.GetFileName(f), File.ReadAllBytes(f)));
        return n;
    }

    static Node FileNode(string name, byte[] data)
    {
        var n = new Node { Name = name.ToLowerInvariant(), Data = data };
        if (data.Length >= 16 && BitConverter.ToUInt32(data, 0) == Rsc7)
        {
            n.Resource = true;
            n.SysFlags = BitConverter.ToUInt32(data, 8);
            n.GfxFlags = BitConverter.ToUInt32(data, 12);
        }
        return n;
    }

    static byte[] Write(Node root)
    {
        // breadth-first order: every directory's children are contiguous and sorted by name
        var order = new List<Node> { root };
        var firstChild = new Dictionary<Node, int>();
        for (int i = 0; i < order.Count; i++)
        {
            Node d = order[i];
            if (!d.IsDir) continue;
            d.Children.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            firstChild[d] = order.Count;
            order.AddRange(d.Children);
        }

        // names table
        var names = new MemoryStream();
        var nameOff = new Dictionary<Node, int>();
        foreach (Node n in order)
        {
            nameOff[n] = (int)names.Length;
            byte[] nb = Encoding.ASCII.GetBytes(n.Name);
            names.Write(nb, 0, nb.Length); names.WriteByte(0);
        }
        while (names.Length % 16 != 0) names.WriteByte(0);
        if (names.Length > 0xFFFF) throw new Exception("trop de noms pour une archive");

        int headerLen = 16 + order.Count * 16 + (int)names.Length;
        long pos = Align(headerLen);
        var offsets = new Dictionary<Node, long>();
        foreach (Node n in order)
        {
            if (n.IsDir) continue;
            offsets[n] = pos;
            pos = Align(pos + n.Data.Length);
        }

        var outBuf = new byte[pos];
        var bw = new BinaryWriter(new MemoryStream(outBuf));
        bw.Write(Magic); bw.Write((uint)order.Count); bw.Write((uint)names.Length); bw.Write(Open);
        foreach (Node n in order)
        {
            if (n.IsDir)
            {
                bw.Write((uint)nameOff[n]); bw.Write(DirMark);
                bw.Write((uint)firstChild[n]); bw.Write((uint)n.Children.Count);
                continue;
            }
            ulong block = (ulong)(offsets[n] / 512);
            if (block > 0x7FFFFF) throw new Exception("archive trop grande");
            if (n.Resource)
            {
                ulong size = (ulong)n.Data.Length;
                if (size >= 0xFFFFFF)
                {
                    // big resource: the entry says 0xFFFFFF and the real size goes into header bytes 7, 14, 5, 2 (as the game's own packs do)
                    n.Data = (byte[])n.Data.Clone();
                    uint len = (uint)n.Data.Length;
                    n.Data[7] = (byte)(len & 0xFF); n.Data[14] = (byte)((len >> 8) & 0xFF);
                    n.Data[5] = (byte)((len >> 16) & 0xFF); n.Data[2] = (byte)((len >> 24) & 0xFF);
                    size = 0xFFFFFF;
                }
                ulong lo = (ulong)nameOff[n] | (size << 16) | ((block | 0x800000UL) << 40);
                bw.Write(lo); bw.Write(n.SysFlags); bw.Write(n.GfxFlags);
            }
            else
            {
                ulong lo = (ulong)nameOff[n] | (0UL << 16) | (block << 40);   // stored, not compressed
                bw.Write(lo); bw.Write((uint)n.Data.Length); bw.Write(0u);
            }
        }
        bw.Write(names.ToArray());
        foreach (Node n in order) if (!n.IsDir) Array.Copy(n.Data, 0, outBuf, offsets[n], n.Data.Length);
        return outBuf;
    }

    static long Align(long v) { return (v + 511) / 512 * 512; }
}
