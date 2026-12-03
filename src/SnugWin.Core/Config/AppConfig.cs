using SnugWin.Core.PhoneScreen;

namespace SnugWin.Core.Config;

public sealed class AppConfig
{
    public PhoneChoice Phone { get; set; } = PhoneChoice.Standard;
    public bool TouchTranslationEnabled { get; set; } = false;
    public int DefaultZoomSteps { get; set; } = 2;
    public Dictionary<string, int> AppZoomSteps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AutoCreateOnPhoneConnect { get; set; } = false;
    public bool IsLandscape { get; set; } = false;
}
