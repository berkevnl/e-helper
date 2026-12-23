using System;
using EHelper.Core;

namespace EHelper.Services
{
    public static class LocalizationManager
    {
        public static string CurrentLanguage { get; set; } = "TR";

        public static bool IsTurkish => CurrentLanguage.Equals("TR", StringComparison.OrdinalIgnoreCase);

        public static string PowerSilent => IsTurkish ? "Sessiz" : "Silent";
        public static string PowerBalanced => IsTurkish ? "Dengeli" : "Balanced";
        public static string PowerTurbo => IsTurkish ? "Turbo" : "Turbo";

        public static string PowerOptionsHeader => IsTurkish ? "PERFORMANS MODU" : "PERFORMANCE MODE";
        // Kartların genişliği dar: alt metinler kısa tutulur (TR'de taşmasın diye).
        public static string PowerSilentSub => IsTurkish ? "Düşük ses" : "Low noise";
        public static string PowerBalancedSub => IsTurkish ? "Günlük" : "Daily";
        public static string PowerTurboSub => IsTurkish ? "Maks. güç" : "Max power";

        public static string GpuModeHeader => IsTurkish ? "Ekran kartı" : "GPU mode";
        public static string GpuEco => IsTurkish ? "Eko" : "Eco";
        public static string GpuStandard => IsTurkish ? "Standart" : "Standard";
        public static string GpuUltimate => "Ultimate";
        public static string GpuEcoTip => IsTurkish ? "Yalnız dahili ekran kartı; NVIDIA kapalı. HDMI çıkışı çalışmaz." : "Integrated GPU only; NVIDIA off. HDMI output will not work.";
        public static string GpuStandardTip => IsTurkish ? "İki ekran kartı birlikte; NVIDIA gerektiğinde çalışır." : "Both GPUs; NVIDIA runs when needed.";
        public static string GpuUltimateTip => IsTurkish ? "Yalnız NVIDIA (MUX). Yeniden başlatma gerektirir." : "NVIDIA only (MUX). Requires a restart.";
        public static string GpuModeDescription(GpuMode mode) => mode switch
        {
            GpuMode.Integrated => IsTurkish ? "Yalnız iGPU" : "iGPU only",
            GpuMode.Discrete => IsTurkish ? "Yalnız dGPU" : "dGPU only",
            _ => "iGPU + dGPU"
        };
        public static string GpuSwitching => IsTurkish ? "Mod değiştiriliyor…" : "Switching mode…";

        /// <summary>Geçişten önce sorulacak onay; onay gerekmiyorsa null.</summary>
        public static string? GpuConfirm(GpuMode current, GpuMode target, bool closesApps)
        {
            if (current == target) return null;
            if (target == GpuMode.Discrete || current == GpuMode.Discrete)
            {
                return IsTurkish
                    ? "Bu değişiklik BIOS ayarını yazar ve bilgisayarı HEMEN yeniden başlatır.\n\nAçık çalışmalarınızı kaydedin. Devam edilsin mi?"
                    : "This writes a BIOS setting and restarts the computer NOW.\n\nSave your work first. Continue?";
            }
            if (target == GpuMode.Integrated && closesApps)
            {
                return IsTurkish
                    ? "NVIDIA ekran kartı kapatılacak ve onu kullanan uygulamalardan kapanmaları istenecek. Çalışmalarınızı kaydedin; HDMI çıkışı çalışmayacak.\n\nDevam edilsin mi?"
                    : "The NVIDIA GPU will be switched off and apps using it will be asked to close. Save your work; HDMI output will not work.\n\nContinue?";
            }
            if (target == GpuMode.Integrated)
            {
                return IsTurkish
                    ? "NVIDIA ekran kartı kapatılacak. Kartı kullanan uygulamaları (oyun vb.) kapatın; HDMI çıkışı çalışmayacak.\n\nDevam edilsin mi?"
                    : "The NVIDIA GPU will be switched off. Close apps that use it (games etc.); HDMI output will not work.\n\nContinue?";
            }
            return null;
        }

        public static string GpuResult(GpuSwitchResult result) => result switch
        {
            GpuSwitchResult.Done => "",
            GpuSwitchResult.DoneRestartAdvised => IsTurkish ? "NVIDIA açıldı. Fanların GPU sıcaklığını görmesi için oyuna girmeden önce yeniden başlatın." : "NVIDIA is on. Restart before gaming so the fans can see the GPU temperature.",
            GpuSwitchResult.RestartRequired => IsTurkish ? "Kaydedildi. Yeniden başlatınca geçerli olur." : "Saved. Takes effect after a restart.",
            GpuSwitchResult.HdmiConnected => IsTurkish ? "HDMI kablosu takılı. Çıkarıp tekrar deneyin." : "HDMI cable is plugged in. Unplug it and retry.",
            GpuSwitchResult.LeaveDiscreteFirst => IsTurkish ? "Önce Standart'ı seçip yeniden başlatın." : "Select Standard and restart first.",
            GpuSwitchResult.RestartPending => IsTurkish ? "Başka bir mod yeniden başlatma bekliyor." : "Another mode is waiting for a restart.",
            GpuSwitchResult.BitLockerOn => IsTurkish ? "BitLocker açık (ya da okunamadı): kurtarma anahtarı sorulabileceği için değiştirilmedi." : "BitLocker is on (or unreadable): not changed, it could ask for the recovery key.",
            GpuSwitchResult.DeviceFailed => IsTurkish ? "NVIDIA kartı açılıp kapatılamadı." : "The NVIDIA GPU could not be switched.",
            GpuSwitchResult.NotAccepted => IsTurkish ? "BIOS bu modu kabul etmedi." : "The BIOS did not accept this mode.",
            _ => IsTurkish ? "Bu cihazda desteklenmiyor." : "Not supported on this device."
        };

        public static string SystemSection => IsTurkish ? "Sistem" : "System";
        public static string OptPcie => IsTurkish ? "Şarjda PCIe güç tasarrufunu kapat" : "Turn off PCIe power saving when plugged in";
        public static string OptPcieDesc => IsTurkish ? "Ekran kartı ve SSD gecikmesi azalabilir; biraz daha fazla güç harcar." : "Can lower GPU and SSD latency; uses slightly more power.";
        public static string OptStandbyNet => IsTurkish ? "Uykuda interneti kapat" : "Turn off internet during sleep";
        public static string OptStandbyNetDesc => IsTurkish ? "Uykudayken pil tüketimini ve ısınmayı azaltır." : "Reduces battery drain and heat while asleep.";
        public static string OptClamshell => IsTurkish ? "Kapak kapalıyken çalışmaya devam et" : "Keep running with the lid closed";
        public static string OptClamshellDesc => IsTurkish ? "Yalnız şarja takılıyken. Şarj çıkarılırsa uyur." : "Only while plugged in. Sleeps if unplugged.";
        public static string OptNvServices => IsTurkish ? "Eko'da NVIDIA servislerini durdur" : "Stop NVIDIA services in Eco";
        public static string OptNvServicesDesc => IsTurkish ? "Standart'a dönünce yeniden başlatılır." : "Started again when you return to Standard.";
        public static string OptCloseGpuApps => IsTurkish ? "Eko'ya geçerken oyun ve GPU uygulamalarını kapat" : "Close games and GPU apps when switching to Eco";
        public static string OptCloseGpuAppsDesc => IsTurkish ? "Kapanmaları istenir, zorla kapatılmaz." : "Apps are asked to close, never forced.";
        public static string OptTopmost => IsTurkish ? "E-Helper'ı diğer pencerelerin üstünde tut" : "Keep E-Helper above other windows";

        public static string CareSection => IsTurkish ? "Hızlı bakım" : "Quick maintenance";
        public static string CareTemp => IsTurkish ? "Geçici dosyalar" : "Temporary files";
        public static string CareTempDesc => IsTurkish ? "3 günden eski geçici dosyaları siler, diskte yer açar." : "Deletes temporary files older than 3 days to free disk space.";
        public static string CareTempButton => IsTurkish ? "Temizle" : "Clean";
        public static string CareRam => IsTurkish ? "Bellek önbelleği" : "Memory cache";
        public static string CareRamDesc => IsTurkish ? "RAM doluyken oyun öncesi boşaltmak takılmayı azaltabilir. Uygulamalar kapanmaz." : "When RAM is full, emptying it before a game can reduce stutter. Apps stay open.";
        public static string CareRamButton => IsTurkish ? "Boşalt" : "Empty";
        public static string CareServices => IsTurkish ? "Arka plan servisleri" : "Background services";
        public static string CareServicesDesc => IsTurkish
            ? "Telemetri, uyumluluk taraması ve çevrimdışı harita servisleri durur; günlük kullanım etkilenmez. E-Helper kapanınca geri gelir."
            : "Stops telemetry, compatibility scans and offline maps; everyday use is not affected. Restored when E-Helper closes.";
        public static string CareServicesPause => IsTurkish ? "Duraklat" : "Pause";
        public static string CareServicesResume => IsTurkish ? "Geri aç" : "Resume";
        public static string CareServicesPaused => IsTurkish ? "Duraklatıldı. E-Helper kapanınca kendiliğinden geri gelir." : "Paused. Restored automatically when E-Helper closes.";
        public static string CareServicesNone => IsTurkish ? "Durdurulacak çalışan servis yok." : "No running service to stop.";
        public static string CareWorking => IsTurkish ? "Çalışıyor…" : "Working…";
        public static string CareFailed => IsTurkish ? "Yapılamadı." : "Could not be done.";
        public static string CareFreed(long bytes)
        {
            double mb = bytes / (1024.0 * 1024);
            if (mb < 1) return IsTurkish ? "Zaten temiz." : "Already clean.";
            string size = mb >= 1024 ? $"{mb / 1024:F1} GB" : $"{mb:F0} MB";
            return IsTurkish ? $"{size} boşaltıldı." : $"{size} freed.";
        }

        public static string KeysSection => IsTurkish ? "Tuş Atamaları" : "Key Assignments";
        public static string CopilotKeyLabel => IsTurkish ? "Copilot tuşu" : "Copilot key";
        public static string CopilotKeyNotSeen => IsTurkish ? "Henüz algılanmadı. Klavyenizde varsa bir kez basın." : "Not detected yet. If your keyboard has one, press it once.";
        public static string CopilotKeySeen => IsTurkish ? "Algılandı" : "Detected";
        public static string CopilotChooseApp => IsTurkish ? "Uygulama seç" : "Choose app";
        public static string CopilotAppNone => IsTurkish ? "Uygulama seçilmedi" : "No app selected";
        public static string CopilotAppMissing => IsTurkish ? "Copilot tuşuna atanan uygulama bulunamadı." : "The app assigned to the Copilot key was not found.";
        public static string CopilotAction(CopilotKeyAction action) => action switch
        {
            CopilotKeyAction.OpenApp => IsTurkish ? "Uygulama aç" : "Open app",
            CopilotKeyAction.OpenEHelper => IsTurkish ? "E-Helper'ı aç" : "Open E-Helper",
            CopilotKeyAction.NextPerformanceMode => IsTurkish ? "Performans modu" : "Performance mode",
            CopilotKeyAction.Screenshot => IsTurkish ? "Ekran alıntısı" : "Screenshot",
            CopilotKeyAction.MuteSound => IsTurkish ? "Sesi kapat/aç" : "Mute/unmute",
            CopilotKeyAction.PlayPause => IsTurkish ? "Oynat/duraklat" : "Play/pause",
            CopilotKeyAction.KeyboardLight => IsTurkish ? "Klavye ışığı" : "Keyboard light",
            CopilotKeyAction.Nothing => IsTurkish ? "Hiçbir şey" : "Nothing",
            _ => IsTurkish ? "Windows varsayılanı" : "Windows default"
        };
        public static string TabGeneral => IsTurkish ? "Genel" : "General";
        public static string TabKeyboard => IsTurkish ? "Klavye" : "Keyboard";
        public static string TabProfiles => IsTurkish ? "Profiller" : "Profiles";

        public static string DisplayHeader => IsTurkish ? "Ekran" : "Display";
        public static string RefreshAuto => IsTurkish ? "Otomatik" : "Auto";
        public static string RefreshAutoTip(int high, int low) => IsTurkish
            ? $"Şarjda {high} Hz, pilde {low} Hz"
            : $"{high} Hz when plugged in, {low} Hz on battery";

        public static string CustomCardTitle => IsTurkish ? "Özel" : "Custom";
        public static string CustomCardSub => IsTurkish ? "Fan eğrisi" : "Fan curve";

        public static string ExtrasButton => IsTurkish ? "Ek Özellikler" : "Extras";
        public static string ExtrasHeader => IsTurkish ? "EK ÖZELLİKLER" : "EXTRAS";
        public static string ExtrasFanProfileLabel => IsTurkish ? "Fan eğrisi profili" : "Fan curve profile";
        public static string ExtrasFanControlLabel => IsTurkish ? "Fan eğrisi kontrolü" : "Fan curve control";
        public static string ExtrasOn => IsTurkish ? "Açık" : "On";
        public static string ExtrasOff => IsTurkish ? "Kapalı" : "Off";
        public static string ProfileEconomy => IsTurkish ? "Tasarruf" : "Economy";
        public static string ProfileBalanced => IsTurkish ? "Dengeli" : "Balanced";
        public static string ProfilePerformance => IsTurkish ? "Performans" : "Performance";
        public static string ExtrasNote => IsTurkish
            ? "Profil seçmek fan eğrisini değiştirir. Güç modu seçilince profil yeniden moda bağlanır."
            : "Choosing a profile changes the fan curve. Selecting a power mode returns the curve to that mode.";
        public static string Close => IsTurkish ? "Kapat" : "Close";

        public static string PlanTitle => IsTurkish ? "Windows güç planı" : "Windows power plan";
        public static string PlanNote => IsTurkish
            ? "Güç planı performans modundan bağımsızdır; yalnızca burada ya da bir profilde değişir."
            : "The power plan is independent of the performance mode; it only changes here or in a profile.";
        public static string PlanSaver => IsTurkish ? "Tasarruf" : "Power saver";
        public static string PlanBalanced => IsTurkish ? "Dengeli" : "Balanced";
        public static string PlanHigh => IsTurkish ? "Performans" : "High performance";
        public static string CustomBaseLabel => IsTurkish ? "Güç limiti" : "Power limit";
        public static string PlanKeep => IsTurkish ? "Değiştirme" : "Keep";
        public static string ProfilePerfSection => IsTurkish ? "Performans modu" : "Performance mode";
        public static string ProfilePlanSection => IsTurkish ? "Windows güç planı" : "Windows power plan";
        public static string ProfileRgbSection => IsTurkish ? "RGB aydınlatma" : "RGB lighting";
        public static string ProfileLedModeLabel => IsTurkish ? "Aydınlatma modu" : "Lighting mode";
        public static string ProfileEditCurve => IsTurkish ? "Bu profilin fan eğrisini düzenle" : "Edit this profile's fan curve";
        public static string ProfileBrightnessLabel => IsTurkish ? "Parlaklık" : "Brightness";
        public static string ProfileSpeedLabel => IsTurkish ? "Hız" : "Speed";
        public static string SumMode => IsTurkish ? "Mod" : "Mode";
        public static string SumPlan => IsTurkish ? "Güç planı" : "Power plan";
        public static string SumRgb => "RGB";
        public static string SumBrightness => IsTurkish ? "parlaklık" : "brightness";
        public static string SumSpeed => IsTurkish ? "hız" : "speed";
        public static string CustomModeDeleteBtn => IsTurkish ? "Sil" : "Delete";
        public static string CustomModeDeleteConfirm(string name) => IsTurkish
            ? $"\"{name}\" silinsin mi? Bu modu kullanan profiller kayıtlı kopyasıyla çalışmaya devam eder."
            : $"Delete \"{name}\"? Profiles using it will keep working with their saved copy.";
        public static string CustomModesTitle => IsTurkish ? "Özel fan modları" : "Custom fan modes";
        public static string CustomModesNone => IsTurkish ? "Henüz özel mod yok. Aşağıdan oluşturabilirsin." : "No custom modes yet. Create one below.";
        public static string CustomModeNewBtn => IsTurkish ? "+ Yeni özel mod" : "+ New custom mode";
        public static string CustomModeEditBtn => IsTurkish ? "Eğriyi düzenle" : "Edit curve";
        public static string CustomModeNameHint => IsTurkish ? "Yeni modun adı" : "New mode name";
        public static string CustomModeDefaultName(int n) => IsTurkish ? $"Özel {n}" : $"Custom {n}";
        public static string CustomModeApply => IsTurkish ? "Bu modu uygula" : "Apply this mode";
        public static string CustomModeRequired => IsTurkish ? "Lütfen bir özel mod seçin veya yeni bir tane oluşturun." : "Please select or create a custom mode.";
        public static string CustomModeHint => IsTurkish ? "Uygulanan özel mod fan eğrisini otomatik çalıştırır. Silinen aktif mod yerine Dengeli kullanılır." : "Applying a custom mode runs its fan curve automatically. If the active mode is deleted, Balanced is used.";
        public static string ProfileNewTitle => IsTurkish ? "Yeni profil" : "New profile";
        public static string ProfileEditTitle => IsTurkish ? "Profili düzenle" : "Edit profile";
        public static string ProfileSectionTarget => IsTurkish ? "Uygulama" : "Application";
        public static string ProfileSectionPerf => IsTurkish ? "Performans modu" : "Performance mode";
        public static string ProfileSectionPlan => IsTurkish ? "Windows güç planı" : "Windows power plan";
        public static string ProfileSectionRgb => IsTurkish ? "RGB aydınlatma" : "RGB lighting";
        public static string ProfileRgbMode => IsTurkish ? "Mod" : "Mode";
        public static string ProfileBrightness => IsTurkish ? "Parlaklık" : "Brightness";
        public static string ProfileSpeed => IsTurkish ? "Hız" : "Speed";
        public static string ProfileBrowse => IsTurkish ? "Gözat" : "Browse";
        public static string ProfileRunningApps => IsTurkish ? "Açık uygulamalardan seç" : "Pick from running apps";
        public static string ProfileName => IsTurkish ? "Profil adı" : "Profile name";
        public static string ProfileFanLinkedNote => IsTurkish ? "Fan eğrisi seçilen performans modundan gelir." : "The fan curve follows the selected performance mode.";

        public static string PlanName(WindowsPowerPlan plan) => plan switch
        {
            WindowsPowerPlan.PowerSaver => PlanSaver,
            WindowsPowerPlan.Balanced => PlanBalanced,
            WindowsPowerPlan.HighPerformance => PlanHigh,
            WindowsPowerPlan.Unchanged => PlanKeep,
            _ => "—",
        };

        public static string CurveReset => IsTurkish ? "Varsayılana dön" : "Restore defaults";
        public static string CurveHint => IsTurkish
            ? "Noktaları sürükleyin. Kesik çizgi diğer fanın eğrisidir."
            : "Drag the points. The dashed line is the other fan's curve.";
        public static string CurveTabCpu => IsTurkish ? "CPU fanı" : "CPU fan";
        public static string CurveTabGpu => IsTurkish ? "GPU fanı" : "GPU fan";
        public static string FanModeLinked => IsTurkish ? "Moda bağlı" : "Mode-linked";
        public static string FanCustomShort => IsTurkish ? "Özel eğri" : "Custom curve";
        public static string PointReadout(int index, int temp, int percent) => IsTurkish
            ? $"Nokta {index + 1}: {temp} °C → %{percent}"
            : $"Point {index + 1}: {temp} °C → {percent}%";

        public static string CustomEditorTitle => IsTurkish ? "Özel Fan Eğrisi" : "Custom Fan Curve";
        public static string CustomEditorDesc => IsTurkish
            ? $"Her sıcaklık noktasında fan yüzdesi ({FanCurveData.MinPercent}–100). Fanlar durmasın diye en az %{FanCurveData.MinPercent}."
            : $"Fan percentage ({FanCurveData.MinPercent}–100) at each temperature point. The {FanCurveData.MinPercent}% minimum keeps the fans spinning.";
        public static string CustomEditorTemp => IsTurkish ? "Sıcaklık" : "Temperature";
        public static string CustomEditorCpu => IsTurkish ? "CPU fanı %" : "CPU fan %";
        public static string CustomEditorGpu => IsTurkish ? "GPU fanı %" : "GPU fan %";
        public static string CustomEditorError(string row) => IsTurkish
            ? $"{row} satırı 0 ile 100 arasında bir sayı olmalı."
            : $"The {row} row must be a number from 0 to 100.";

        public static string SystemResourcesHeader => IsTurkish ? "SİSTEM KAYNAKLARI" : "SYSTEM RESOURCES";
        public static string CpuHeader => IsTurkish ? "İŞLEMCİ" : "CPU";
        public static string GpuCardHeader => IsTurkish ? "EKRAN KARTI" : "GPU";
        public static string UsageLabel => IsTurkish ? "Kullanım" : "Usage";
        public static string FanLabel => IsTurkish ? "Fan" : "Fan";
        public static string RamBellek => IsTurkish ? "RAM (Bellek)" : "RAM (Memory)";
        public static string SsdDepolama => IsTurkish ? "SSD (Depolama)" : "SSD (Storage)";

        public static string RgbKeyboardHeader => IsTurkish ? "RGB Klavye Aydınlatma" : "RGB Keyboard Lighting";
        public static string BrightnessSliderTitle => IsTurkish ? "Parlaklık" : "Brightness";

        public static string LedStatic => IsTurkish ? "Sabit" : "Static";
        public static string LedBreathing => IsTurkish ? "Nefes" : "Breathing";
        public static string LedDynamic => IsTurkish ? "Dinamik" : "Dynamic";
        public static string LedCycle => IsTurkish ? "Spektrum" : "Spectrum";
        public static string LedRainbow => IsTurkish ? "Gökkuşağı" : "Rainbow";
        public static string LedTripleZone => IsTurkish ? "3-Bölge" : "3-Zone";
        public static string ColorLabel => IsTurkish ? "Renk" : "Color";
        public static string ZoneColorsTitle => IsTurkish ? "Bölge Renkleri" : "Zone Colors";

        public static string CycleSpeedTitle => IsTurkish ? "Hız" : "Speed";
        public static string SpeedSlow => IsTurkish ? "Yavaş" : "Slow";
        public static string SpeedMedium => IsTurkish ? "Orta" : "Medium";
        public static string SpeedFast => IsTurkish ? "Hızlı" : "Fast";

        public static string ZoneLeftShort => IsTurkish ? "Sol" : "Left";
        public static string ZoneCenterShort => IsTurkish ? "Orta" : "Center";
        public static string ZoneRightShort => IsTurkish ? "Sağ" : "Right";

        public static string SettingsTitle => IsTurkish ? "Ayarlar" : "Settings";
        public static string StartWithWindowsTitle => IsTurkish ? "Başlangıçta Çalıştır" : "Start with Windows";
        public static string StartWithWindowsDesc => IsTurkish ? "Windows açıldığında E-Helper otomatik başlatılsın" : "Launch E-Helper automatically on Windows startup";
        public static string SendDataTitle => IsTurkish ? "Veri Gönder" : "Send data";
        public static string SendDataDesc => IsTurkish ? "E-Helper'ın geliştirilmesine katkı sağlayın: sistem özetini ve son işlemleri GitHub'da açılan sayfada, kendiniz onaylayarak gönderin." : "Help improve E-Helper: send a system summary and recent actions via the GitHub page, which you submit yourself.";
        public static string SendDataBtn => IsTurkish ? "Veri Gönder" : "Send data";
        public static string SendDataSaved(string path) => IsTurkish ? $"Rapor kaydedildi: {path}" : $"Report saved: {path}";
        public static string AppColorThemeTitle => IsTurkish ? "Uygulama Renk Teması" : "Application Color Theme";
        public static string AppColorThemeDesc => IsTurkish ? "Çerçeve, vurgu ve aktif seçimlerin parlama rengi" : "Border, accent, and active selection glow color";

        public static string ProfilesTitle => IsTurkish ? "Hazır Profiller" : "Custom Profiles";
        public static string ProfilesDesc => IsTurkish ? "Oyun veya uygulamalara özel otomatik güç ve aydınlatma profilleri" : "Automatic power and lighting profiles for games or apps";
        public static string AddProfileBtn => IsTurkish ? "+ Profil Ekle" : "+ Add Profile";
        public static string NoProfiles => IsTurkish ? "Henüz bir profil eklenmedi." : "No profiles added yet.";
        public static string ProfileSetupBannerTitle => IsTurkish ? "🎯 Profil Ayar Modu" : "🎯 Profile Setup Mode";
        public static string ProfileSetupBannerDesc => IsTurkish ? "Güç ve RGB ayarlarını seçip onaylayın" : "Select power & RGB settings to confirm";
        public static string ConfirmSettings => IsTurkish ? "Onayla" : "Confirm";
        public static string Cancel => IsTurkish ? "İptal" : "Cancel";
        public static string Save => IsTurkish ? "Kaydet" : "Save";
        public static string ProfileNameLabel => IsTurkish ? "Profil Adı" : "Profile Name";
        public static string ProfileAppLabel => IsTurkish ? "Bağlı Uygulama (.exe)" : "Linked Application (.exe)";
        public static string SelectRunningApp => IsTurkish ? "-- Çalışan Uygulamalardan Seçin --" : "-- Select From Running Apps --";
        public static string Browse => IsTurkish ? "Gözat..." : "Browse...";
        public static string NewProfileHeader => IsTurkish ? "Yeni Profil Kaydet" : "Save New Profile";
        public static string EditProfileHeader => IsTurkish ? "Profili Düzenle" : "Edit Profile";
        public static string RecaptureSettingsBtn => IsTurkish ? "⚙️ Ayarları Yeniden Belirle" : "⚙️ Re-select Settings";
        public static string DeleteProfileTooltip => IsTurkish ? "Profili Sil" : "Delete Profile";
        public static string EditProfileTooltip => IsTurkish ? "Profili Düzenle" : "Edit Profile";
        public static string ProfileActivated => IsTurkish ? "- Profil: " : "- Profile: ";

        public static string Refresh => IsTurkish ? "Yenile" : "Refresh";
        public static string Exit => IsTurkish ? "Çıkış" : "Exit";

        public static string ColorDialogTitle => IsTurkish ? "Renk Seçimi" : "Color";
        public static string ColorOkButton => IsTurkish ? "Tamam" : "OK";
        public static string ColorCancelButton => IsTurkish ? "İptal" : "Cancel";

        public static string UpdatingStatus => IsTurkish ? "Güncelleniyor..." : "Updating...";
        public static string DownloadingStatus => IsTurkish ? "İndiriliyor" : "Downloading";
        public static string ExtractingStatus => IsTurkish ? "Paket açılıyor ve güncelleniyor..." : "Extracting & updating...";
        public static string UpdateBannerTitle => IsTurkish ? "Güncellemesi Mevcut" : "Update Available";
        public static string UpdateNow => IsTurkish ? "Güncelle" : "Update";
        public static string UpToDate => IsTurkish ? "- Güncel" : "- Up to date";
        public static string CloseTooltip => IsTurkish ? "Kapat / Tepsiye Gizle" : "Close / Hide to Tray";
        public static string ThemeTooltip => IsTurkish ? "Tema (Koyu / Açık)" : "Theme (Dark / Light)";
        public static string LanguageTooltip => IsTurkish ? "Dil (TR / EN)" : "Language (TR / EN)";

        public static string KeyboardSleepTimer => IsTurkish ? "Klavye Uyku Zamanlayıcısı" : "Keyboard Sleep Timer";
        public static string SleepDisabled => IsTurkish ? "Devre Dışı" : "Disabled";
        public static string Sleep15s => IsTurkish ? "15 saniye" : "15 seconds";
        public static string Sleep30s => IsTurkish ? "30 saniye" : "30 seconds";
        public static string Sleep45s => IsTurkish ? "45 saniye" : "45 seconds";
        public static string Sleep60s => IsTurkish ? "60 saniye" : "60 seconds";
        public static string Sleep5m => IsTurkish ? "5 dakika" : "5 minutes";
        public static string SleepOffLabel => IsTurkish ? "Kapalı" : "Off";

        public static string TrayOpen => IsTurkish ? "E-Helper'ı Aç" : "Open E-Helper";
        public static string PowerLabel => IsTurkish ? "Güç" : "Power";
        public static string CapturedSettingsLabel => IsTurkish ? "Seçilen Donanım Ayarları:" : "Captured Hardware Settings:";
        public static string ProfileNameRequired => IsTurkish ? "Lütfen profil adı girin." : "Please enter a profile name.";
        public static string ProfileAppRequired => IsTurkish ? "Lütfen bir uygulama (.exe) seçin." : "Please select an application (.exe).";
        public static string ProfileAppDuplicate(string name) => IsTurkish
            ? $"Bu uygulamanın zaten bir profili var: \"{name}\". Yeni profil eklemek yerine onu düzenleyin."
            : $"This application already has a profile: \"{name}\". Edit that one instead of adding another.";

        public static string GetPowerModeName(PowerMode mode) => mode switch
        {
            PowerMode.Silent => PowerSilent,
            PowerMode.Turbo => PowerTurbo,
            _ => PowerBalanced
        };

        public static string GetLedModeName(LedMode mode) => mode switch
        {
            LedMode.Rainbow => LedRainbow,
            LedMode.Cycle => LedCycle,
            LedMode.Breathing => LedBreathing,
            LedMode.ColorfulCycle => LedDynamic,
            LedMode.TripleZone => LedTripleZone,
            _ => LedStatic
        };

        public static string GetSpeedName(int speed) => speed switch
        {
            1 => SpeedMedium,
            2 => SpeedFast,
            _ => SpeedSlow
        };

        /// <summary>"(%100)" or "(%100, Hızlı)" for animated modes.</summary>
        public static string FormatLedDetails(ILightingProfile p)
        {
            string bright = p.LedBrightness switch { 0 => "%0", 1 => "%50", _ => "%100" };
            return p.LedMode is LedMode.Rainbow or LedMode.Cycle
                ? $"({bright}, {GetSpeedName(p.CycleSpeed)})"
                : $"({bright})";
        }

        /// <summary>Long label used in the sleep timer menu and tooltip.</summary>
        public static string GetSleepOptionLabel(int seconds) => seconds switch
        {
            15 => Sleep15s,
            30 => Sleep30s,
            45 => Sleep45s,
            60 => Sleep60s,
            300 => Sleep5m,
            _ => SleepDisabled
        };

        /// <summary>Compact label shown next to the sleep timer icon.</summary>
        public static string GetSleepShortLabel(int seconds) => seconds switch
        {
            15 or 30 or 45 or 60 => $"{seconds}s",
            300 => IsTurkish ? "5dk" : "5m",
            _ => SleepOffLabel
        };
    }
}
