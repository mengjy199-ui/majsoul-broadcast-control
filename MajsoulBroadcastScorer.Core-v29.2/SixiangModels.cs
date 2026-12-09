namespace MajsoulBroadcastScorer.Core.V27;

public sealed class SixiangPortraitSettings : IEquatable<SixiangPortraitSettings>
{
    public const double DefaultScale = 1.0;
    public const double DefaultPosX = 30.0;
    public const double DefaultPosY = 22.0;

    public string Path { get; set; } = string.Empty;
    public double Scale { get; set; } = DefaultScale;
    public double PosX { get; set; } = DefaultPosX;
    public double PosY { get; set; } = DefaultPosY;

    public void Normalize()
    {
        Path = Path?.Trim() ?? string.Empty;
        Scale = double.IsFinite(Scale) ? Math.Clamp(Scale, 0.6, 2.5) : DefaultScale;
        PosX = double.IsFinite(PosX) ? Math.Clamp(PosX, 0, 100) : DefaultPosX;
        PosY = double.IsFinite(PosY) ? Math.Clamp(PosY, 0, 100) : DefaultPosY;
    }

    public void ResetTransform()
    {
        Scale = DefaultScale;
        PosX = DefaultPosX;
        PosY = DefaultPosY;
    }

    public void Clear() => Path = string.Empty;

    public SixiangPortraitSettings Clone() => (SixiangPortraitSettings)MemberwiseClone();

    public bool Equals(SixiangPortraitSettings? other) => other is not null
        && Path == other.Path && Scale.Equals(other.Scale) && PosX.Equals(other.PosX) && PosY.Equals(other.PosY);

    public override bool Equals(object? other) => Equals(other as SixiangPortraitSettings);

    public override int GetHashCode() => HashCode.Combine(Path, Scale, PosX, PosY);
}
