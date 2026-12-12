using Settle.Files;
using Settle.Settings;

namespace Settle.Features.WindowsUser;

internal sealed class AutoPlay : Setting
{
    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "autoPlay";
    public override SettingType Type => SettingType.Boolean;
}
