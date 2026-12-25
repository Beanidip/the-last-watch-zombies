using System.Buffers.Binary;

namespace SeventhNightZombies;

// Compact form of the explored-zone list (2.10, save v12). The old JSON list
// spent about 30 bytes per zone and was rebuilt on the main thread at every
// autosave; on a server with 170,000 explored zones that is about 5 MB each
// time. Zones are grouped into 32x32 regions, one bit per zone: 140 bytes for
// up to 1,024 zones. The text is rebuilt only when a new zone was explored.
public static class ExploredLedger
{
    const int Side = 32, Bytes = Side * Side / 8, Record = 12 + Bytes;

    public static string Pack(IEnumerable<WatchZone> zones)
    {
        var regions = new SortedDictionary<(int D, int X, int Z), byte[]>();
        foreach (var zone in zones)
        {
            var key = (zone.Dimension, zone.X >> 5, zone.Z >> 5);
            if (!regions.TryGetValue(key, out var bits)) regions[key] = bits = new byte[Bytes];
            int index = (zone.Z & 31) * Side + (zone.X & 31);
            bits[index >> 3] |= (byte)(1 << (index & 7));
        }
        if (regions.Count == 0) return null;
        var data = new byte[regions.Count * Record];
        int at = 0;
        foreach (var (key, bits) in regions)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), key.D);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at + 4), key.X);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at + 8), key.Z);
            bits.CopyTo(data, at + 12);
            at += Record;
        }
        return Convert.ToBase64String(data);
    }

    // Throws InvalidDataException on damaged text: the caller refuses the save
    // rather than overwriting it.
    public static List<WatchZone> Unpack(string text)
    {
        var result = new List<WatchZone>();
        if (string.IsNullOrEmpty(text)) return result;
        byte[] data;
        try { data = Convert.FromBase64String(text); }
        catch (FormatException e) { throw new InvalidDataException("Corrupt explored-zone ledger", e); }
        if (data.Length % Record != 0) throw new InvalidDataException("Corrupt explored-zone ledger");
        for (int at = 0; at < data.Length; at += Record)
        {
            int d = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)),
                rx = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4)),
                rz = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 8));
            for (int i = 0; i < Side * Side; i++)
                if ((data[at + 12 + (i >> 3)] & (1 << (i & 7))) != 0)
                    result.Add(new WatchZone(d, rx * Side + (i & 31), rz * Side + (i >> 5)));
        }
        return result;
    }
}
