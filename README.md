<p align="center">
  <img src="docs/hero.jpg" alt="E-Helper — Casper Excalibur kontrol paneli ve ayarlar penceresi" width="100%">
</p>

<p align="center">
  <b>Casper Excalibur için hafif, açık kaynak kontrol merkezi.</b>
</p>

<p align="center">
  <a href="https://github.com/berkevnl/E-Helper/releases/latest"><img src="https://img.shields.io/badge/%C4%B0ndir-Windows_10_%7C_11-74E83A?style=for-the-badge&labelColor=1f2328" alt="Son sürümü indir" height="36"></a>
  &nbsp;
  <a href="https://www.instagram.com/ehelper.official/"><img src="https://img.shields.io/badge/Instagram-@ehelper.official-C13584?style=for-the-badge&logo=instagram&logoColor=E4405F&labelColor=1f2328" alt="Instagram: @ehelper.official" height="36"></a>
</p>

<p align="center">
  <a href="https://github.com/berkevnl/E-Helper/releases/latest"><img src="https://img.shields.io/github/v/release/berkevnl/E-Helper?style=flat-square&labelColor=1f2328&color=3f9d2f&label=s%C3%BCr%C3%BCm" alt="Son sürüm"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/lisans-GPL--3.0-3f9d2f?style=flat-square&labelColor=1f2328" alt="GPL-3.0"></a>
</p>

<p align="center">
  <a href="README_en.md">English</a> ·
  <a href="#kurulum">Kurulum</a> ·
  <a href="#özellikler">Özellikler</a> ·
  <a href="#uyumluluk">Uyumluluk</a> ·
  <a href="#kaynak-koddan-derleme">Derleme</a>
</p>

---

## Deneysel Linux desteği

E-Helper için yerel .NET/Avalonia tabanlı bir **deneysel Linux portu** bulunmaktadır. Geliştirme ortamı Casper Excalibur G770 / CP231 ve Arch tabanlı Linux üzerinde Hyprland/Wayland'dir; diğer modeller için uyumluluk garantisi verilmez.

Depo kökünde, normal kullanıcınızla:

```bash
bash linux/install.sh
```

Betik uygulamayı ve ayrı Excalibur WMI kernel modülünü derler; DKMS, donanım erişim izinleri, ikon ve masaüstü girdisini kurar. Sistem değişikliklerinde sudo ister; grafik uygulama root olarak çalışmaz. Erişim izinleri mevcut oturumda uygulanır, çıkış yapmak gerekmez. Linux sürümü Windows sürümünün tüm özelliklerini henüz sunmaz. Linux derleme telemetrisi kurulum/CI/paketleme akışlarında kapalıdır; bağımlılıklar lock dosyalarıyla sabitlenir.

Desteklenen özellikler, sınırlamalar, sürücünün kaynağı ve lisans bilgileri için **[Linux kurulum ve kullanım belgesine](linux/README.md)** bakın. Aşağıdaki genel tanıtım ve Windows kurulum adımları özgün Windows sürümünü anlatır.

Linux kurulum/kaldırma ön kontrolleri, hedef dosyalardaki symlink ve hardlink bağlantılarını reddeder; değiştirilmiş dosyaları korur.

GPU kullanımı, destekleniyorsa yenilemeler arasındaki NVIDIA örneklerinin ortalamasıdır; kısa hareketler ve %1 altındaki değerler kaybolmaz.

## Genel Bakış

**E-Helper**, üreticinin *Excalibur Control Center* yazılımına hafif bir alternatiftir. Laptopun gömülü denetleyicisiyle (EC) ACPI WMI üzerinden, NVIDIA ekran kartıyla ise NVML üzerinden haberleşir.

- **Sistem tepsisinde çalışır:** Tek tıkla kompakt bir kontrol paneli açılır.
- **Kurulum gerektirmez:** Tek bir taşınabilir exe, ayrıca .NET yüklemeye gerek yoktur.
- **Arka plan servisi ve telemetri yoktur:** Ayarlar'daki **Veri Gönder** butonuna basmadıkça hiçbir veri bilgisayarınızdan çıkmaz; basarsanız da GitHub issue'yu kendiniz gönderirsiniz.

[G-Helper](https://github.com/seerge/g-helper)'dan ilham alınmıştır.

## Neden E-Helper?

| | Üretici Control Center | E-Helper |
| :--- | :--- | :--- |
| **Bellek kullanımı** | Yüzlerce MB | Tepside ~5–10 MB · panel açıkken ~30–50 MB |
| **Arka plan servisleri** | Birden fazla sürekli servis | Yok |
| **Telemetri / analiz** | Açık | Yok; yalnızca sizin göndereceğiniz isteğe bağlı rapor |
| **Kurulum** | Kurulum sihirbazı ve sürücüler | Tek taşınabilir exe |
| **Panel açılış süresi** | Saniyeler | Anında |
| **Yeniden başlatma sonrası ayarlar** | Sıfırlanabilir | Oturum açıldıktan sonra otomatik uygulanır |
| **Güncellemeler** | Elle indirme | Uygulama içinden tek tıkla |

## 📦 Kurulum

1. **[Son sürüm](https://github.com/berkevnl/E-Helper/releases/latest)** sayfasından `E-Helper-vX.Y.Z-win-x64.zip` dosyasını indirin.
2. Kalıcı bir klasöre çıkarın, örneğin `C:\Tools\E-Helper`.
3. **[PawnIO](https://pawnio.eu/)** sürücüsünü kurun (`PawnIOLib.dll` sağlar). EC fan kontrolü için gereklidir. Kurulu değilse E-Helper yine çalışır, ancak fan kontrolü kapalı kalır.
4. `E-Helper.exe` dosyasını **yönetici olarak** çalıştırın.
5. Uygulama saatin yanındaki sistem tepsisine yerleşir. Paneli açmak için simgeye tıklayın.
6. İsterseniz **Ayarlar** bölümünden **Başlangıçta çalıştır** seçeneğini açın.

Ayarlar `%LOCALAPPDATA%\E-Helper\config.json` dosyasında saklanır.

> [!TIP]
> Release sayfasında sıkıştırılmamış `E-Helper.exe` (~155 MB) dosyası da bulunur. ZIP paketi (~63 MB) aynı uygulamayı içerir ve daha hızlı iner. Fan kontrolünün EC modülü ikisinde de exe'nin içindedir; ayrı bir `pawnio` klasörü gerekmez.

## Özellikler

### Güç modları
- **Sessiz**, **Dengeli** ve **Turbo** modları doğrudan EC'ye yazılır.
- Her modun kendi fan eğrisi vardır. İki fan da CPU ve GPU'nun en sıcak olanına göre çalışır, böylece birlikte hızlanır.
- **Özel fan modları:** **Özel** kartı bir eğri düzenleyici açar (CPU ve GPU için sıcaklıktan fan yüzdesine). Fanlar durmasın diye en düşük değer %20'dir. Özel modlar profillerde yeniden kullanılabilir.
- **Uyku:** Bilgisayar uykuya girerken fanlar EC'nin otomatik kontrolüne bırakılır, uyanınca eğri yeniden uygulanır.
- Windows güç planı performans modundan bağımsızdır; **Ek Özellikler** veya profil üzerinden ayarlanır.

### Ekran kartı modu ve ekran
| Mod | Çalışan ekran kartı | Bilmeniz gerekenler |
| :--- | :--- | :--- |
| **Eko** | Yalnız dahili | NVIDIA kapanır, HDMI çıkışı çalışmaz. HDMI kablosu takılıyken geçilmez. |
| **Standart** | İkisi birlikte | NVIDIA gerektiğinde çalışır. Eko'dan döndükten sonra, oyuna girmeden önce yeniden başlatın; fanlar GPU sıcaklığını ancak o zaman görür. |
| **Ultimate** | Yalnız NVIDIA (MUX) | Açarken de kapatırken de bilgisayar yeniden başlatılır. |

- Bölüm yalnız BIOS ekran kartı modunu bildiriyorsa görünür.
- Sistem diskinde BitLocker açıksa Ultimate'a geçiş ve Ultimate'tan çıkış yapılmaz; Windows kurtarma anahtarı isteyebilir.
- Dahili ekranın yenileme hızı: **Otomatik** (şarjda en yüksek, pilde 60 Hz), 60 Hz veya en yüksek. Yalnız Windows birden fazla hız sunuyorsa görünür.

### Ek Özellikler
- Windows güç planı: Tasarruf, Dengeli veya Yüksek performans. Pencere, o anda etkin olan planı gösterir.
- Hazır profiller: uygulama profillerini ekleyin, düzenleyin veya silin.
- **Copilot tuşu ataması:** uygulama açma, E-Helper'ı açma, performans modu, ekran alıntısı, sesi kapatma, oynat/duraklat, klavye ışığı veya hiçbir şey. Atama yapılmadıkça tuş Windows'a bırakılır.

**Sistem seçenekleri** (desteklenmeyen seçenek görünmez)
- Şarjda PCIe güç tasarrufunu kapatma.
- Uykuda interneti kapatma (yalnız Modern Standby kullanan cihazlarda).
- Şarjdayken kapak kapalı çalışma. Kapak kapalıyken şarj çıkarılırsa bilgisayar uyur; E-Helper kapanınca kapak ayarı eski hâline döner.
- Eko'da NVIDIA servislerini durdurma. Standart'a dönünce yeniden başlatılırlar.
- Eko'ya geçerken oyun ve GPU uygulamalarını kapatma. Kapanmaları istenir, zorla kapatılmaz.
- E-Helper'ı diğer pencerelerin üstünde tutma.

**Hızlı bakım** (yalnız siz düğmeye basınca çalışır)
- **Geçici dosyalar:** 3 günden eski geçici dosyaları siler.
- **Bellek önbelleği:** Windows'un bekleyen belleğini boşaltır; açık uygulamalar kapanmaz.
- **Arka plan servisleri:** Windows'un telemetri, uyumluluk taraması ve çevrimdışı harita servislerini duraklatır. **Geri aç** düğmesiyle, E-Helper kapanınca veya bilgisayar yeniden başlayınca geri gelirler.

### Canlı donanım verileri
- İşlemci ve ekran kartı sıcaklığı, fan hızı (RPM) ve kullanım oranı.
- NVIDIA ekran kartı sıcaklığı sürücüden **NVML** ile okunur; EC sensöründen daha doğrudur.
- RAM ve sistem diski (C:) kullanımı.
- Tepsi simgesinin üzerine gelindiğinde panel açılmadan CPU/GPU sıcaklığı ve fan hızı görünür.

### RGB klavye aydınlatması
| Mod | Açıklama |
| :--- | :--- |
| **Sabit** | Tüm klavyede tek renk |
| **Nefes** | Donanım tabanlı nefes efekti |
| **Dinamik** | Donanım tabanlı renk döngüsü |
| **Spektrum** | Tüm tuşlarda eş zamanlı, akıcı renk geçişi |
| **Gökkuşağı** | Soldan sağa akan gökkuşağı dalgası |
| **3 Bölge** | Sol, orta ve sağ bölgeye ayrı renk |

- Parlaklık: **Kapalı / %50 / %100**.
- Spektrum ve Gökkuşağı için animasyon hızı: **Yavaş / Orta / Hızlı**.
- HSV paleti, HEX girişi ve hazır renklerle renk seçici; seçilen renk klavyede anında önizlenir.
- **Uyku zamanlayıcısı:** 15 sn, 30 sn, 45 sn, 60 sn veya 5 dk hareketsizlikten sonra klavye ışığını kapatır. Klavye, fare veya touchpad hareketiyle son ayarlarla geri açılır.

### Uygulama profilleri
- Herhangi bir oyun ya da uygulamaya (`.exe`) güç modu (veya özel fan modu), Windows güç planı ve aydınlatma ayarı bağlanabilir.
- Her uygulamanın tek profili olabilir.
- Uygulama çalışırken profil otomatik uygulanır; uygulama kapandığında kendi ayarlarınıza geri dönülür.
- Uygulama, çalışan işlemler listesinden seçilebilir ya da exe dosyasına göz atılarak eklenebilir.

### Arayüz
- Koyu ve açık tema, 8 farklı vurgu rengi.
- Türkçe ve İngilizce; yeniden başlatmadan anında değişir.
- İsteğe bağlı Windows ile başlatma (Görev Zamanlayıcı üzerinden; oturum açılışında UAC sorusu çıkmaz).
- Açılışta otomatik güncelleme kontrolü; tek tıkla indirir, uygulamayı değiştirir ve yeniden başlatır.

## Uyumluluk

E-Helper, Quanta ACPI/WMI EC arayüzünü kullanan **Casper Excalibur** laptoplar için geliştirilmiştir.

| Durum | Modeller |
| :--- | :--- |
| ✅ **Donanımda test edildi** | G770 · G850 · G860 · G870 · G911 |
| 🟡 **Çalışması beklenen** (aynı EC arayüzü) | G780 · G900 · G920 |

> [!NOTE]
> Desteklenmeyen cihazlarda E-Helper **simülasyon modunda** açılır ve donanıma hiçbir komut göndermez.

**Gereksinimler**
- Windows 10 veya 11 (64-bit).
- Yönetici izni. Windows, ACPI WMI erişimi için bunu zorunlu tutar.
- NVIDIA ekran kartı isteğe bağlıdır; GPU sıcaklığı, kullanım verileri ve ekran kartı modu için gerekir.

## Nasıl Çalışır

```
┌──────────────────────────────────────────────────────────────┐
│                 E-Helper  (WPF · .NET 8)                     │
│   Tepsi paneli · Ayarlar · Profil izleyici · Güncelleyici    │
└───────────────┬───────────────────────────────┬──────────────┘
                │ ACPI WMI (root\WMI)           │ NVML
                ▼                               ▼
     ┌──────────────────────┐        ┌──────────────────────┐
     │  Casper / Quanta EC  │        │  NVIDIA GPU sürücüsü │
     │  güç · fan · RGB     │        │  sıcaklık · fan · %  │
     └──────────────────────┘        └──────────────────────┘
```

- **EC köprüsü:** Komutlar `RW_GMWMI` WMI sınıfı üzerinden `SMI_STRUCT_S` paketleri olarak gönderilir.
  - `0xFA00` okuma · `0xFB00` yazma
  - Alt fonksiyonlar: `0x0100` LED · `0x0200` CPU/GPU verileri · `0x0203` ekran kartı modu · `0x0205` fan hızı · `0x0206` fan kontrolü · `0x0300` güç modu
- **NVML:** `nvml.dll` çalışma anında yüklenir. NVIDIA sürücüsü yoksa veya kart D3 uykusunda/boşta iken NVML çağrısı atlanır; böylece Optimus cihazlarda ekran kartı gereksiz yere uyandırılmaz.
- **Ekran kartı modu:** BIOS modu bildirmiyorsa hiçbir şey yazılmaz. Eko'da NVIDIA aygıtı ayrıca Windows'un `pnputil` aracıyla devre dışı bırakılır.
- **Başlangıç:** `HighestAvailable` yetkili bir zamanlanmış görev, E-Helper'ı oturum açılışında başlatır. EC açılış sırasında durumunu sıfırlayabildiği için kayıtlı ayarlar kısa bir süre sonra yeniden uygulanır.
- **Bellek:** Panel gizlendiğinde çalışma belleği küçültülür; tepsideki bellek kullanımı düşük kalır.
- **Gizlilik:** Otomatik yapılan tek ağ isteği, GitHub Releases API'sine yapılan güncelleme kontrolüdür. **Veri Gönder** yalnızca raporu `%LOCALAPPDATA%\E-Helper\diagnostics\` altına kaydeder ve tarayıcıda önceden doldurulmuş bir GitHub issue sayfası açar; kendiliğinden hiçbir şey yüklemez. Rapor kullanıcı adı, bilgisayar adı veya dosya yolu içermez.
- **Tanılama günlüğü:** Özelliklerin başarı/hata sayıları ve önemli olaylar, 256 KB ile sınırlı yerel bir dosyada tutulur.

## Kaynak Koddan Derleme

**Gereksinimler:** Windows 10/11 x64 ve [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (veya üzeri).

```powershell
git clone https://github.com/berkevnl/E-Helper.git
cd E-Helper

# Release derlemesi
dotnet build src/EHelper/EHelper.csproj -c Release

# Bağımsız tek dosya derlemesi + release ZIP (çıktı: publish-standalone\)
powershell -ExecutionPolicy Bypass -File scripts/build-and-sign.ps1 -SkipSign
```

Uygulama sürümü yalnızca `src/EHelper/EHelper.csproj` içinde tanımlıdır.

### Proje yapısı

```
src/EHelper/
├── Core/          Temel tipler: güç/LED enum'ları, FanCurve, IHardwareProvider, AppProfile, donanım algılama
├── Hardware/
│   ├── Casper/      ACPI WMI üzerinden EC köprüsü, SMI paket yapısı, ekran kartı modu, Windows güç planları
│   ├── Common/      NVIDIA NVML entegrasyonu
│   └── Simulation/  Desteklenmeyen cihazlarda kullanılan simülasyon sağlayıcısı
├── Services/      Telemetri, fan eğrisi, profil izleyici, klavye uyku zamanlayıcısı, güncelleyici,
│                  başlangıç görevi, dil desteği, bellek optimizasyonu, ekran yenileme hızı,
│                  sistem seçenekleri, güç/kapak olayları, Copilot tuşu, hızlı bakım
├── Config/        Ayar modeli ve config.json kaydı
├── UI/            Ayarlar, Ek Özellikler, fan eğrisi ve profil düzenleyici, renk seçici, tepsi simgesi, tema yardımcıları
├── MainWindow.*   Tepsi kontrol paneli
└── App.*          Başlatma, tek örnek kontrolü, servislerin bağlanması
scripts/build-and-sign.ps1   Bağımsız ve framework'e bağlı exe'leri ile release ZIP'ini üretir
```

## Kaldırma

1. **Ayarlar**'dan Windows ile başlatmayı kapatın, sonra tepsi simgesinden uygulamadan çıkın.
2. `E-Helper.exe` dosyasını ve ayarların tutulduğu `%LOCALAPPDATA%\E-Helper` klasörünü silin.

PawnIO ayrı bir programdır; Windows'un uygulama listesinden kaldırılır.

## Kod İmzası

E-Helper sürümleri şu an **imzasızdır**.

## Gizlilik

E-Helper kişisel veri toplamaz ve telemetri göndermez. Kendiliğinden yaptığı tek ağ isteği, GitHub Releases API'sine yapılan güncelleme kontrolüdür; GitHub bu istekte IP adresinizi ve uygulama sürümünü görür ([GitHub gizlilik bildirimi](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement)). Bunun dışında, siz istemedikçe hiçbir bilgi başka bir sisteme aktarılmaz.

## Katkıda Bulunma

Hata bildirimleri ve pull request'ler memnuniyetle karşılanır. Donanımla ilgili bir sorun bildirirken lütfen tam Excalibur modelinizi ve BIOS sürümünüzü belirtin.

## Teşekkür

**[G-Helper](https://github.com/seerge/g-helper)** ve geliştiricisi [Seerge](https://github.com/seerge)'den ilham alınmıştır.

## Lisans ve Sorumluluk Reddi

Proje **[GNU GPL v3.0](LICENSE)** lisansı altında, hiçbir garanti verilmeden dağıtılır.

E-Helper bağımsız bir topluluk projesidir; Casper Bilgisayar Sistemleri A.Ş. ile bağlantısı yoktur ve onun tarafından desteklenmez. *Casper*, *Excalibur*, *Windows* ve *NVIDIA* ilgili sahiplerinin ticari markalarıdır; yalnızca uyumluluğu belirtmek için kullanılmıştır.

<p align="center">
  <a href="https://hub.xerj.org/contributors/berkevnl"><img src="https://hub.xerj.org/contributors/berkevnl/badge.svg" alt="XERJ Derlem Merkezi katkıcısı"></a>
</p>
