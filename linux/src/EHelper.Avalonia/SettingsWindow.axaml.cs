using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using EHelper.Linux;
using EHelper.Platform;
using EHelper.Services;

namespace EHelper.Desktop;
public sealed partial class SettingsWindow : Window
{
    private LinuxSettings settings;
    private readonly Action<LinuxSettings> changed;
    private readonly IHardwareBackend backend;
    public SettingsWindow() : this(new(), _ => { }, new MockHardwareBackend()) { }
    public SettingsWindow(LinuxSettings current, Action<LinuxSettings> onChanged, IHardwareBackend hardware)
    {
        InitializeComponent(); settings = current; changed = onChanged; backend = hardware;
        TxtTitle.Text = LocalizationManager.SettingsTitle;
        TxtStartTitle.Text = LocalizationManager.StartWithWindowsTitle;
        TxtStartDesc.Text = LocalizationManager.IsTurkish ? "Otomatik başlatma bu Linux sürümünde kullanılamıyor" : "Autostart unavailable in this Linux version";
        TxtStartDesc.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        ChkStartWithWindows.IsEnabled = false;
        TxtSendDataTitle.Text = LocalizationManager.IsTurkish ? "Donanım durumu" : "Hardware status";
        TxtSendDataDesc.Text = LocalizationManager.IsTurkish ? "Sensörleri, pil durumunu ve desteklenen özellikleri görüntüleyin." : "View sensors, battery status and supported features.";
        BtnSendData.Content = LocalizationManager.IsTurkish ? "Ayrıntıları göster" : "Show details";
        TxtThemeColorTitle.Text = LocalizationManager.AppColorThemeTitle;
        TxtThemeColorDesc.Text = LocalizationManager.AppColorThemeDesc;
        TxtThemeColorDesc.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        UpdateChecks();
    }
    private void UpdateChecks()
    {
        foreach (var (check, color) in new[] { (CheckCyan,"#22D3EE"), (CheckBlue,"#3B82F6"), (CheckPurple,"#8B5CF6"), (CheckPink,"#EC4899"), (CheckRed,"#EF4444"), (CheckOrange,"#F97316"), (CheckAmber,"#EAB308"), (CheckGreen,"#10B981") })
            check.IsVisible = color.Equals(settings.AccentColor, StringComparison.OrdinalIgnoreCase);
    }
    private void PresetColor_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string color }) return;
        settings = settings with { AccentColor = color }; changed(settings); UpdateChecks();
    }
    private async void BtnSendData_Click(object? sender, RoutedEventArgs e) => await new HardwareDetailsWindow(backend).ShowDialog(this);
    private void ChkStartWithWindows_Changed(object? sender, RoutedEventArgs e) { }
    private void BtnClose_Click(object? sender, RoutedEventArgs e) => Close();
    private void Window_MouseLeftButtonDown(object? sender, PointerPressedEventArgs e)
    { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.GetPosition(this).Y < 60) BeginMoveDrag(e); }
}
