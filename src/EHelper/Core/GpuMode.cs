namespace EHelper.Core
{
    /// <summary>Ekran kartı modu. Değerler BIOS'a (SMI 0x0203) yazılan değerlerdir.</summary>
    public enum GpuMode : uint
    {
        /// <summary>Hibrit (Standart): iki GPU birlikte, NVIDIA gerektiğinde.</summary>
        Hybrid = 1,
        /// <summary>Harici (Ultimate, MUX): yalnız NVIDIA; yeniden başlatınca geçerli olur.</summary>
        Discrete = 2,
        /// <summary>Dahili (Eko): NVIDIA Windows'ta kapatılır.</summary>
        Integrated = 3
    }

    /// <summary>BIOS'un bildirdiği mod ve HDMI kablosunun takılı olup olmadığı (HDMI NVIDIA'ya bağlıdır).</summary>
    public sealed record GpuModeReading(GpuMode Mode, bool HdmiConnected);

    public enum GpuSwitchResult
    {
        Done,
        /// <summary>
        /// Eko'dan Standart'a dönüldü. EC, uyku ya da yeniden başlatmaya kadar GPU sıcaklığını okumaz; EC'nin kendi
        /// fan kontrolü GPU ısısını görmediği için kullanıcı uyarılmalı.
        /// </summary>
        DoneRestartAdvised,
        /// <summary>BIOS'a yazıldı; bilgisayar yeniden başlatılmalı.</summary>
        RestartRequired,
        Unsupported,
        HdmiConnected,
        /// <summary>Ultimate ile açıldı; Eko'ya geçmeden önce Standart + yeniden başlatma gerekir.</summary>
        LeaveDiscreteFirst,
        /// <summary>Başka bir mod yeniden başlatmayı bekliyor.</summary>
        RestartPending,
        BitLockerOn,
        DeviceFailed,
        NotAccepted
    }
}
