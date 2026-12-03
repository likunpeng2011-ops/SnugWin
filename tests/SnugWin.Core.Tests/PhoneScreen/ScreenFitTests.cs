using SnugWin.Core.PhoneScreen;
using Xunit;

namespace SnugWin.Core.Tests.PhoneScreen;

public sealed class ScreenFitTests
{
    [Fact]
    public void Standard_Produces540x1080_AndLandscapeSwapsDimensions()
    {
        var fit = ScreenFit.Standard;
        Assert.Equal(540, fit.BaseWidth);
        Assert.Equal(new SizeD(540, 1080), fit.SizeForWidth(fit.BaseWidth));
        Assert.Equal(new SizeD(1080, 540), fit.SizeForWidth(fit.BaseWidth, landscape: true));
        Assert.Equal(540, fit.Widths[0]);
        Assert.Equal(1080, fit.Widths[^1]);
    }

    [Fact]
    public void ShortScreen16By9_WithInset_WidensBaseWidthToReachMinHeight800()
    {
        var fit = ScreenFit.FromPhone(new PhoneScreenSpec(750, 1334, 375), uuInset: 91.0);
        Assert.True(fit.BaseWidth > 540);
        Assert.True(fit.SizeForWidth(fit.BaseWidth).Height >= ScreenFit.MinHeight);
    }

    [Fact]
    public void FoldableInnerScreen_WithInset_ClampsRatioToSquare()
    {
        var fit = ScreenFit.FromPhone(new PhoneScreenSpec(2208, 2480, 740), uuInset: 91.0);
        Assert.Equal(ScreenFit.MinRatio, fit.Ratio);
        Assert.Equal(800, fit.BaseWidth);
    }

    [Fact]
    public void WidthToFit_FindsSmallestStepOrCapsAtMaxWidth()
    {
        var fit = ScreenFit.Standard;
        var area = new SizeD(540, 922);

        // Fits within tolerance
        Assert.Equal(540, fit.WidthToFit(new SizeD(542, 922), area, 540));

        // Needs wider step (e.g. minimum width 650)
        int widened = fit.WidthToFit(new SizeD(650, 900), area, 540);
        Assert.Equal(650, widened);

        // Exceeds max width -> caps at 1080
        int capped = fit.WidthToFit(new SizeD(1400, 900), area, 540);
        Assert.Equal(ScreenFit.MaxWidth, capped);
    }
}
