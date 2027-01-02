using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using EHelper.Platform;
using EHelper.Services;

namespace EHelper.Desktop;
public sealed partial class ExtrasWindow : Window
{
    private readonly IHardwareBackend backend;
    private bool busy;
    private bool driverPlans;
    private string ProfileName(string name) => driverPlans ? name switch { "balanced" => "gaming", "performance" => "high-power", _ => name } : name;
    public ExtrasWindow() : this(new MockHardwareBackend()) { }
    public ExtrasWindow(IHardwareBackend hardware)
    {
        InitializeComponent(); backend = hardware;
        Title = LocalizationManager.ExtrasHeader;
        TxtExtrasHeader.Text = LocalizationManager.ExtrasHeader;
        TxtPlanTitle.Text = LocalizationManager.IsTurkish ? "Güç profili" : "Power profile";
        BtnPlanSaver.Content = LocalizationManager.PlanSaver; BtnPlanBalanced.Content = LocalizationManager.PlanBalanced; BtnPlanHigh.Content = LocalizationManager.PlanHigh;
        TxtProfilesHeader.Text = LocalizationManager.IsTurkish ? "Hazır Profiller" : "Application profiles";
        TxtProfilesDesc.Text = LocalizationManager.IsTurkish ? "Uygulama profilleri Linux'ta henüz kullanılamıyor." : "Application profiles are not yet available on Linux.";
        BtnAddProfile.Content = LocalizationManager.IsTurkish ? "+ Yeni Profil" : "+ New profile"; BtnAddProfile.IsEnabled = false;
        Opened += async (_, _) => await Refresh();
    }
    private async Task Refresh()
    {
        try
        {
            var s = await Task.Run(backend.Read);
            driverPlans = s.ProfileBackend == "excalibur_wmi";
            BtnPlanBalanced.Content = driverPlans ? LocalizationManager.IsTurkish ? "Oyun" : "Gaming" : LocalizationManager.PlanBalanced;
            var writable = s.Capabilities.Any(c => c.Name == "Performance profile" && c.Writable);
            foreach (var (button, name) in new[] { (BtnPlanSaver, "low-power"), (BtnPlanBalanced, ProfileName("balanced")), (BtnPlanHigh, ProfileName("performance")) })
            {
                button.IsEnabled = writable && s.Profiles.Contains(name);
                var selected = button.IsEnabled && s.Profile == name;
                button.Background = (IBrush)Avalonia.Application.Current!.Resources[selected ? "CardActiveBg" : "CardHoverBg"]!;
                button.BorderBrush = (IBrush)Avalonia.Application.Current.Resources["CardActiveBorder"]!;
                button.BorderThickness = new Avalonia.Thickness(selected ? 1 : 0);
                ToolTip.SetTip(button, button.IsEnabled ? "platform_profile: " + name : LocalizationManager.IsTurkish ? "Kullanılamıyor" : "Unavailable");
            }
        }
        catch (Exception e) { TxtPlanTitle.Text = e.Message; BtnPlanSaver.IsEnabled = BtnPlanBalanced.IsEnabled = BtnPlanHigh.IsEnabled = false; }
    }
    private async Task Apply(string name)
    {
        if (busy) return;
        busy = true;
        try { var result = await Task.Run(() => backend.SetProfile(ProfileName(name))); ToolTip.SetTip(TxtPlanTitle, result.Message); }
        finally { busy = false; }
        await Refresh();
    }
    private async void BtnPlanSaver_Click(object? sender, RoutedEventArgs e) => await Apply("low-power");
    private async void BtnPlanBalanced_Click(object? sender, RoutedEventArgs e) => await Apply("balanced");
    private async void BtnPlanHigh_Click(object? sender, RoutedEventArgs e) => await Apply("performance");
    private void BtnAddProfile_Click(object? sender, RoutedEventArgs e) { }
    private void BtnExtrasClose_Click(object? sender, RoutedEventArgs e) => Close();
    private void Window_MouseLeftButtonDown(object? sender, PointerPressedEventArgs e)
    { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.GetPosition(this).Y < 60) BeginMoveDrag(e); }
}
