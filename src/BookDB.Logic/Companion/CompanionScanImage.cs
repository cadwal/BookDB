namespace BookDB.Logic.Companion;

/// <summary>One photo from a scan, already cropped and downscaled by the phone.</summary>
public sealed record CompanionScanImage(int ImageTypeId, byte[] Jpeg);
