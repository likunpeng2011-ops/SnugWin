using SnugWin.Core.Touch;

namespace SnugWin.Core.PhoneScreen;

/// <summary>
/// 虚拟手机屏的屏幕比例与多档分辨率适配计算。
/// </summary>
public sealed record ScreenFit
{
    public const int DesignWidth = 540;
    public const int MinWidth = 540;
    public const int MinHeight = 800;
    public const int MaxWidth = 1080;
    public const int Step = 10;
    public const double MinRatio = 1.0;
    public const double MaxRatio = 2.0;

    /// <summary>
    /// CrossDesk 全屏推流无工具栏遮挡，默认上下安全边距为 0。
    /// </summary>
    public const double DefaultUuInset = 0.0;
    public const double AssumedPoints = 400.0;
    public const double BaseHomeBarHeight = 28.0;

    public double Ratio { get; }
    public int BaseWidth { get; }
    public IReadOnlyList<int> Widths { get; }

    public static readonly ScreenFit Standard = FromPhone(PhoneChoice.Standard.Screen);

    private ScreenFit(double ratio)
    {
        Ratio = Math.Clamp(ratio, MinRatio, MaxRatio);
        var all = Enumerable.Range(0, (MaxWidth - MinWidth) / Step + 1)
            .Select(i => MinWidth + i * Step)
            .ToList();

        BaseWidth = all.FirstOrDefault(w => Math.Round(w * Ratio, MidpointRounding.AwayFromZero) >= MinHeight);
        if (BaseWidth == 0) BaseWidth = MaxWidth;

        Widths = all.Where(w => w >= BaseWidth).ToList();
    }

    public static ScreenFit FromPhone(PhoneScreenSpec phone, double uuInset = DefaultUuInset)
    {
        double points = phone.Points ?? AssumedPoints;
        double ratio = (double)phone.Height / phone.Width - 2.0 * uuInset / points;
        return new ScreenFit(ratio);
    }

    public static ScreenFit FromRatio(double ratio) => new(ratio);

    public SizeD SizeForWidth(int width, bool landscape = false)
    {
        double h = Math.Round(width * Ratio, MidpointRounding.AwayFromZero);
        return landscape ? new SizeD(h, width) : new SizeD(width, h);
    }

    /// <summary>
    /// 窗口铺满当前档位可放区域后，若被最小尺寸顶住，则计算能容纳它的最窄档位。
    /// </summary>
    public int WidthToFit(SizeD actualWindow, SizeD availableArea, int currentWidth)
    {
        const double tolerance = 2.0;
        if (actualWindow.Width <= availableArea.Width + tolerance &&
            actualWindow.Height <= availableArea.Height + tolerance)
        {
            return currentWidth;
        }

        double needed = Math.Max(
            currentWidth * actualWindow.Width / availableArea.Width,
            currentWidth * actualWindow.Height / availableArea.Height);

        int ceilNeeded = (int)Math.Ceiling(needed);
        foreach (int w in Widths)
        {
            if (w >= ceilNeeded) return w;
        }
        return MaxWidth;
    }

    public static double ScaleForWidth(double screenWidth) => screenWidth / DesignWidth;

    public static double HomeBarHeight(double screenWidth) =>
        Math.Round(BaseHomeBarHeight * ScaleForWidth(screenWidth), MidpointRounding.AwayFromZero);

    public static TouchRegion CreateTouchRegion(RectD phoneScreenBounds) =>
        new(phoneScreenBounds, ScaleForWidth(phoneScreenBounds.Width));

    public override string ToString()
    {
        var s = SizeForWidth(BaseWidth);
        return $"{BaseWidth}×{(int)s.Height}";
    }
}
