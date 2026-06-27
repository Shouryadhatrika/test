namespace GpsTracking.TCP;

public class AvlRecord
{
    public DateTime Timestamp { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public short Altitude { get; set; }
    public ushort Heading { get; set; }
    public byte Satellites { get; set; }
    public ushort Speed { get; set; }
    public byte Priority { get; set; }
    public int EventId { get; set; }
    public bool Ignition { get; set; }
    public byte GsmSignal { get; set; }
    public float BatteryVoltage { get; set; }
    public string Status { get; set; } = "NoSignal";
}

public static class Codec8Parser
{
    /// <summary>
    /// Parse IMEI handshake packet: [2-byte length][IMEI bytes]
    /// </summary>
    public static string? ParseImei(byte[] buf)
    {
        if (buf.Length < 2) return null;
        ushort len = ReadUInt16BE(buf, 0);
        if (buf.Length < 2 + len) return null;
        return System.Text.Encoding.ASCII.GetString(buf, 2, len);
    }

    /// <summary>
    /// Parse Codec 8 or Codec 8 Extended data packet
    /// </summary>
    public static List<AvlRecord>? ParsePacket(byte[] buf)
    {
        try
        {
            int offset = 0;
            uint preamble = ReadUInt32BE(buf, offset); offset += 4;
            if (preamble != 0) return null;

            uint dataLength = ReadUInt32BE(buf, offset); offset += 4;
            byte codecId = buf[offset++];
            if (codecId != 0x08 && codecId != 0x8E) return null;

            byte recordCount = buf[offset++];
            var records = new List<AvlRecord>();

            for (int i = 0; i < recordCount; i++)
            {
                var rec = new AvlRecord();

                // Timestamp (8 bytes, Unix ms)
                ulong tsHigh = ReadUInt32BE(buf, offset); offset += 4;
                ulong tsLow  = ReadUInt32BE(buf, offset); offset += 4;
                long ms = (long)(tsHigh * 4294967296UL + tsLow);
                rec.Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

                rec.Priority = buf[offset++];

                // GPS
                rec.Longitude  = ReadInt32BE(buf, offset) / 10_000_000.0; offset += 4;
                rec.Latitude   = ReadInt32BE(buf, offset) / 10_000_000.0; offset += 4;
                rec.Altitude   = ReadInt16BE(buf, offset);                 offset += 2;
                rec.Heading    = ReadUInt16BE(buf, offset);                offset += 2;
                rec.Satellites = buf[offset++];
                rec.Speed      = ReadUInt16BE(buf, offset);                offset += 2;

                // IO elements
                if (codecId == 0x08)
                    offset = ParseIoCodec8(buf, offset, rec);
                else
                    offset = ParseIoCodec8Ext(buf, offset, rec);

                rec.Status = DetermineStatus(rec);
                records.Add(rec);
            }

            return records;
        }
        catch { return null; }
    }

    private static int ParseIoCodec8(byte[] buf, int offset, AvlRecord rec)
    {
        rec.EventId = buf[offset++];
        offset++; // skip total IO count

        // 1-byte IOs
        byte c1 = buf[offset++];
        for (int i = 0; i < c1; i++)
        {
            byte id  = buf[offset++];
            byte val = buf[offset++];
            if (id == 239) rec.Ignition      = val == 1;
            if (id == 21)  rec.GsmSignal     = val;
        }
        // 2-byte IOs
        byte c2 = buf[offset++];
        for (int i = 0; i < c2; i++)
        {
            byte   id  = buf[offset++];
            ushort val = ReadUInt16BE(buf, offset); offset += 2;
            if (id == 66) rec.BatteryVoltage = val / 1000f;
        }
        // 4-byte IOs
        byte c4 = buf[offset++]; offset += c4 * 5;
        // 8-byte IOs
        byte c8 = buf[offset++]; offset += c8 * 9;
        return offset;
    }

    private static int ParseIoCodec8Ext(byte[] buf, int offset, AvlRecord rec)
    {
        rec.EventId = ReadUInt16BE(buf, offset); offset += 2;
        offset += 2; // skip total IO count

        ushort c1 = ReadUInt16BE(buf, offset); offset += 2;
        for (int i = 0; i < c1; i++)
        {
            ushort id  = ReadUInt16BE(buf, offset); offset += 2;
            byte   val = buf[offset++];
            if (id == 239) rec.Ignition  = val == 1;
            if (id == 21)  rec.GsmSignal = val;
        }
        ushort c2 = ReadUInt16BE(buf, offset); offset += 2;
        for (int i = 0; i < c2; i++)
        {
            ushort id  = ReadUInt16BE(buf, offset); offset += 2;
            ushort val = ReadUInt16BE(buf, offset); offset += 2;
            if (id == 66) rec.BatteryVoltage = val / 1000f;
        }
        ushort c4 = ReadUInt16BE(buf, offset); offset += 2; offset += c4 * 6;
        ushort c8 = ReadUInt16BE(buf, offset); offset += 2; offset += c8 * 10;
        return offset;
    }

    public static string DetermineStatus(AvlRecord r)
    {
        if (r.Satellites < 3)              return "NoSignal";
        if (r.Ignition && r.Speed > 5)    return "Running";
        if (r.Ignition && r.Speed <= 5)   return "Idle";
        return "Stop";
    }

    // ── Big-endian helpers ──────────────────────────────────────
    private static uint   ReadUInt32BE(byte[] b, int o) =>
        (uint)((b[o] << 24) | (b[o+1] << 16) | (b[o+2] << 8) | b[o+3]);
    private static int    ReadInt32BE(byte[] b, int o) =>
        (b[o] << 24) | (b[o+1] << 16) | (b[o+2] << 8) | b[o+3];
    private static ushort ReadUInt16BE(byte[] b, int o) =>
        (ushort)((b[o] << 8) | b[o+1]);
    private static short  ReadInt16BE(byte[] b, int o) =>
        (short)((b[o] << 8) | b[o+1]);
}
