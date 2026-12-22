namespace BatTray.Core.Hid.Protocols;

/// <summary>
/// Battery reports of the ARDOR GAMING Fury V2 mouse on the shared receiver 1D57:FA60, which <see cref="XentaProtocol"/>
/// listens to.
/// </summary>
/// <remarks>
/// The receiver's collection on usage page 0x000A (usage 0x0000) pushes 5-byte input reports
/// <c>03 00 40 [tier] [x]</c>. The low nibble of the tier byte is 3 and the high nibble encodes the level:
/// 1 = 25 %, 3 = 50 %, 7 = 75 %, F = 100 %. The fifth byte changes with the level and is not a signature.
/// Observed on hardware: <c>03 00 40 33 07</c> = 50 % and <c>03 00 40 73 08</c> = 75 %; the 25 % and 100 % codes
/// come from the vendor application's decoding. The other mice on this receiver send their model code in byte 1.
/// Source: an end-user capture documented by BatteryHub (notes only; no code reused).
/// </remarks>
public static class ArdorFuryProtocol
{
    public const string ModelName = "ARDOR GAMING Fury V2";

    /// <summary>Level from a <c>03 00 40 [tier] [x]</c> report, or null for any other report.</summary>
    public static int? ParseReport(ReadOnlySpan<byte> report)
    {
        if (report.Length < 5 || report[0] != 0x03 || report[1] != 0x00 || report[2] != 0x40 || (report[3] & 0x0F) != 0x03)
            return null;
        return (report[3] >> 4) switch
        {
            0x1 => 25,
            0x3 => 50,
            0x7 => 75,
            0xF => 100,
            _ => null,
        };
    }
}
