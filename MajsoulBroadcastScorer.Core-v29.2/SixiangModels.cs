using System.Text.Json.Serialization;

namespace MajsoulBroadcastScorer.Core.V27;

public sealed class SixiangPortraitSettings : IEquatable<SixiangPortraitSettings>, IJsonOnDeserializing
{
    public const double DefaultScale = 1.0;
    public const double DefaultPosX = 0.0;
    public const double DefaultPosY = 0.0;

    public string Path { get; set; } = string.Empty;
    public double Scale { get; set; } = DefaultScale;
    public double PosX { get; set; } = DefaultPosX;
    public double PosY { get; set; } = DefaultPosY;
    public bool UsesLegacyFocus { get; set; }

    void IJsonOnDeserializing.OnDeserializing() => UsesLegacyFocus = true;

    public void Normalize()
    {
        Path = Path?.Trim() ?? string.Empty;
        Scale = double.IsFinite(Scale) ? Math.Clamp(Scale, 0.5, 6.0) : DefaultScale;
        PosX = NormalizePosition(PosX, 30);
        PosY = NormalizePosition(PosY, 22);
    }

    public void ConvertLegacyFocus(double imageAspect)
    {
        if (!UsesLegacyFocus) return;
        UsesLegacyFocus = false;
        if (!double.IsFinite(imageAspect) || imageAspect <= 0)
        {
            PosX = DefaultPosX;
            PosY = DefaultPosY;
            return;
        }

        const double cardAspect = 266.0 / 166.0;
        var widthRatio = Math.Min(1, cardAspect / imageAspect);
        var heightRatio = Math.Min(1, imageAspect / cardAspect);
        PosX = ToOffset(PosX, widthRatio);
        PosY = ToOffset(PosY, heightRatio);
        Normalize();
    }

    private double NormalizePosition(double value, double legacyDefault)
    {
        if (!double.IsFinite(value)) return UsesLegacyFocus ? legacyDefault : 0;
        return UsesLegacyFocus ? Math.Clamp(value, 0, 100) : Math.Clamp(value, -80, 80);
    }

    private double ToOffset(double focus, double frameToImageRatio) =>
        Math.Round((50 - Math.Clamp(focus, 0, 100)) * (1 - frameToImageRatio / Scale) * 2) / 2;

    public void ResetTransform()
    {
        Scale = DefaultScale;
        PosX = DefaultPosX;
        PosY = DefaultPosY;
        UsesLegacyFocus = false;
    }

    public void Clear() => Path = string.Empty;

    public SixiangPortraitSettings Clone() => (SixiangPortraitSettings)MemberwiseClone();

    public bool Equals(SixiangPortraitSettings? other) => other is not null
        && Path == other.Path && Scale.Equals(other.Scale) && PosX.Equals(other.PosX) && PosY.Equals(other.PosY)
        && UsesLegacyFocus == other.UsesLegacyFocus;

    public override bool Equals(object? other) => Equals(other as SixiangPortraitSettings);

    public override int GetHashCode() => HashCode.Combine(Path, Scale, PosX, PosY, UsesLegacyFocus);
}
