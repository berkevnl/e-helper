# E-Helper — deneysel Linux portu

E-Helper'ın C# ve Avalonia ile geliştirilen yerel Linux sürümüdür. Özgün uygulamanın düzeni, görselleri ve paylaşılabilen C# kodu korunur. Wine veya Proton kullanmaz; .NET üzerinde çalışır. Linux uygulaması, testleri, paketleme dosyaları ve ayrı kernel modülü bu klasördedir. Windows projesinin kaynakları değiştirilmez.

**Linux desteği deneyseldir.** Şu anki geliştirme ve doğrulama ortamı Casper Excalibur G770, Intel Core i5-12450H, NVIDIA RTX 3050 Laptop, CP231 BIOS ve Arch tabanlı Linux üzerinde Hyprland/Wayland'dir. Bu, bütün Excalibur modelleri ve BIOS sürümleri için uyumluluk garantisi değildir.

## Kurulum

Depoyu indirdikten sonra, depo kökünde normal kullanıcınızla çalıştırın:

```bash
bash linux/install.sh
```

Betiği `sudo bash linux/install.sh` şeklinde başlatmayın. Yalnızca sistem kurulumu ve eksik bağımlılıkların kurulması sırasında sudo parolanız istenir. Grafik uygulama root olarak çalışmaz.

Kurulum betiği:

- Arch üzerinde eksik derleme ve çalışma bağımlılıklarını kurar; kendiliğinden tam sistem güncellemesi yapmaz.
- Modeli, BIOS'u, WMI arayüzünü ve çalışan kernelin başlıklarını kontrol eder.
- Avalonia uygulamasını ve CLI'yi derler, otomatik testleri çalıştırır.
- Excalibur kernel modülünü çalışan kernele karşı derler ve DKMS ile kurar.
- Dar kapsamlı udev erişim kuralını kurar ve mevcut oturumdaki kullanıcıya erişimi hemen verir. **Çıkış yapmak veya yeniden başlatmak gerekmez.** Bu izinler sonraki cihaz oluşturma olaylarında da uygulanır.
- Uygulama menüsüne özgün ikonuyla **E-Helper** girdisini, ayrıca `e-helper` ve `e-helper-cli` komutlarını ekler.

Farklı içeriğe sahip yönetilmeyen dosyalar veya değiştirilmiş yönetilen dosyalar üzerine yazmak yerine kurulum durur. Kernel başlıklarının çalışan kernel ile eşleşmesi gerekir. DKMS, uygun başlıklar kurulu olduğunda sonraki kernel güncellemelerinde modülü yeniden derler. Kurulum güvenlik kısıtlamalarını devre dışı bırakmaz; desteklenmeyen model/kernel durumlarında durur.

Yalnızca kontrol veya sistem kurulumu yapmadan derleme için:

```bash
bash linux/install.sh --check
bash linux/install.sh --build-only
```

`--build-only` çıktıları `linux/out/build.XXXXXX/` altında tutulur; betik gerçek GUI ve CLI yollarını sonunda yazar. Kurulum taze derlemeleri kullanır, açık bir geliştirme penceresinin `out/gui` dosyalarını yayın sırasında ezmez.

Önceki kurulumu olanlar, yeniden derlemeden mevcut oturumdaki izinleri yenileyebilir:

```bash
sudo bash linux/scripts/refresh-access.sh
```

## Kaldırma ve sürücü güncellemesi

Doğrudan kurulum için:

```bash
bash linux/uninstall.sh
```

Kaldırıcı önce bütün yönetilen dosyaları doğrular; değiştirilmiş dosyaları silmek yerine durur. GUI/CLI, masaüstü girdisi ve dar erişim politikasını kaldırır, mevcut sysfs yazma izinlerini geri alır. Kullanıcı ayarları ve kernel modülü varsayılan olarak korunur. Root izinleri yalnızca kaldırma aşamasında istenir.

DKMS bileşenini de kaldırmak için `bash linux/uninstall.sh --remove-driver` kullanılabilir. Modül hâlâ yüklüyse bu işlem durur; sürücü kendiliğinden kaldırılmaz veya zorla unload edilmez. Eski 1.0.0 kurulumunun ayrı kaynak/registration kayıtlarına dokunulmaz. Paket yöneticisiyle kurulan sürüm `sudo pacman -R e-helper-linux` ile kaldırılmalıdır. Paket kaldırma hook'u dar donanım izinlerini geri alır; kullanıcı ayarlarını ve yerel UID yapılandırmasını saklar.

1.0.1 yeni bir DKMS sürümüdür; 1.0.0 kaynaklarının üzerine yazılmaz. Varsayılan kurulum çalışan modülü kaldırmaz. Eski bir sürüm bellekteyse yeni sürümün yalnızca diske kurulduğunu açıkça bildirir. Reboot atmadan etkinleştirmek için E-Helper'ı kapatıp şu açık isteği kullanabilirsiniz:

```bash
bash linux/install.sh --reload-driver
```

Bu seçenek yalnızca etkin sürüm farklıysa normal `modprobe -r` / `modprobe` sırasını kullanır; kaldırma başarısızsa durur, zorla kaldırma yapmaz. Aynı 1.0.1 zaten çalışıyorsa modüle dokunulmaz. İlk kurulumda modül normal yüklenir. Hiçbir seçenek otomatik reboot yapmaz. G770/CP231 üzerinde 1.0.1 kurulumu, kullanıcı tarafından reboot olmadan yeniden yükleme, sürüm ve gerçek fan okumaları doğrulandı; soğuk açılış, fiziksel RGB/efekt ve kaldırma sonuçları ayrıca doğrulanmalıdır.

## Donanım desteği

| Özellik | Durum |
| --- | --- |
| CPU sıcaklıkları | Mevcut hwmon ve thermal arayüzlerinden okunur. |
| GPU sıcaklığı | NVIDIA'nın yerel NVML kitaplığı bulunduğunda okunur. |
| dGPU kullanımı | NVML `nvmlDeviceGetUtilizationRates` GPU yüzdesi; gerçek boşta kullanım `%0`, okunamayan sensör `—%` gösterilir. |
| Fan devirleri | Excalibur sürücüsünün hwmon arayüzünden gerçek RPM değerleri okunur. |
| Klavye RGB, parlaklık ve efekt | Sürücünün LED arayüzü üzerinden; cihazın sunduğu bölgeler ve modlarla sınırlıdır. |
| Performans profilleri | Varsa standart `platform_profile`; yoksa doğrulanmış Excalibur güç planı arayüzü kullanılır. |
| Pil durumu | Mevcut `power_supply` arayüzünden okunur. |
| Pil şarj sınırı | Yalnızca kernel `charge_control_end_threshold` sunuyorsa kullanılabilir. |
| Elle fan hızı / fan eğrisi | Kullanılamaz; incelenen sürücü bu arayüzü sunmuyor. |

G770/CP231 üzerinde RGB, parlaklık, fan okuma ve güç planları cihaz sahibi tarafından çalışır olarak bildirilmiştir. Bu geliştirme ortamında gerçek sensör okuma ve sürücü algılama ayrıca doğrulanmıştır. Diğer modellerde aynı desteğin bulunduğu varsayılmaz. Kurulumun model/BIOS listesi G770/CP221, G770/CP231 ve G870/CQ141 ile sınırlıdır; listedeki her cihaz bu çalışma sırasında fiziksel olarak test edilmemiştir.

Excalibur sürücüsündeki `pwm1` dosyası **fan hızı değildir**: güç planını seçer (`high-power=1`, `gaming=2`, `text=3`, `low-power=4`). Uygulama bunu genel fan PWM arayüzü gibi kullanmaz. Mevcut olmayan özellikler kullanılamaz gösterilir; sensör değeri veya başarılı işlem uydurulmaz. `--mock` yalnızca açıkça seçilen test arka ucudur.

## WMI sürücüsünün kaynağı ve lisansı

Linux WMI sürücüsü Kayra Sarı'nın [thekayrasari/excalibur](https://github.com/thekayrasari/excalibur) deposundan alınmıştır. İncelenen ve bu ağaçta tutulan revizyon:

```text
ec785aecc0c191c03e580b369542209517a432e2
```

Kaynak dosyalar [drivers/excalibur](drivers/excalibur/) altında, kullanıcı uygulamasından ayrı tutulur. Bu portta kilitleme ve CP231 düzeltmeleri içeren **1.0.1 bakım sürümü** bulunur. Aşağıdaki hash alınan **özgün** `excalibur.c` dosyasına aittir; değiştirilmiş yerel dosyanın hash’i değildir:

```text
200017cfeabc3345439cb97c28c4db1d422a6beeddb72db06413ffc9629b5737
```

Sürücünün `LICENSE` dosyası MIT metni taşırken C kaynak başlığı GPL-2.0-or-later, modül lisans bildirimi ise GPL v2 belirtir. Bu farklılık [ayrı lisans incelemesinde](docs/DRIVER-LICENSE.md) belgelenmiştir; özgün geliştiriciden açıklama gerekir. Hiçbir bildirim değiştirilmeden korunmuştur. Bu farklılık gizlenmemiştir; özgün lisans ve telif bildirimleri korunur. Sürücüyü yeniden dağıtırken bu farklılık dikkate alınmalıdır. Ayrıntılar [sürücü notlarında](drivers/excalibur/README.e-helper.md) ve [protokol incelemesinde](docs/PROTOCOL.md) bulunur.

E-Helper'ın özgün geliştiricisi [berkevnl](https://github.com/berkevnl/e-helper)'dir. Uygulamanın [GPL-3.0 lisansı](../LICENSE), telif bildirimleri ve görselleri korunur. Üçüncü taraf bağımlılıkların bildirimleri [THIRD-PARTY-NOTICES.txt](docs/THIRD-PARTY-NOTICES.txt) dosyasındadır.

## Güvenlik ve erişim modeli

Uygulama donanıma kernelin sunduğu sysfs, hwmon, LED sınıfı ve güç profili arayüzleri üzerinden erişir. Ham EC yazımı veya kullanıcı alanından belgelenmemiş WMI çağrısı yapmaz. BIOS değiştirmez, firmware yüklemez ve termal korumaları kapatmaz. Modül yükleme, açıkça çalıştırılan kurulum betiğine aittir; uygulamanın açılması modül yüklemez.

Erişim politikası yalnızca Excalibur klavyesinin `color`, `mode`, `brightness` dosyalarına ve doğrulanmış `excalibur_wmi/pwm1` güç planı dosyasına yazma izni verir. Kurulumu yapan kullanıcının UID'si root tarafından yönetilen `/etc/e-helper/hardware-user` dosyasında tutulur; izinler mevcut oturumda da geçerlidir. Ham erişim dosyaları veya başka cihazların PWM kontrolleri açılmaz. Kullanıcı açıkça işlem yapmadan uygulama başlangıcında donanım ayarı uygulanmaz.

## Kullanım ve geliştirme

Uygulama menüsünden **E-Helper**'ı açın veya terminalde çalıştırın:

```bash
e-helper
e-helper-cli status
e-helper-cli watch
```

Hyprland/Wayland altında yerel Wayland arka ucu kullanılır. Sorun gidermek için `e-helper --x11` ile XWayland seçilebilir. `--no-nvml`, NVIDIA sorgularını kapatır; NVML sorguları uyuyan harici GPU'yu uyandırabilir. Ayarlar `$XDG_CONFIG_HOME/e-helper/linux.json` altında, değişken tanımlı değilse `~/.config/e-helper/linux.json` içinde saklanır.

Elle geliştirme için `linux/` dizininde:

```bash
dotnet build E-Helper.Linux.slnx -c Release -m:1 -p:UseSharedCompilation=false
dotnet run --project tests/EHelper.Tests -c Release --no-build
python3 scripts/verify-ui-layout.py
python3 tests/test_installation.py
python3 tests/test_driver.py
dotnet run --project src/EHelper.Avalonia -c Release --no-build
```

Arch `PKGBUILD` dosyası [packaging/arch](packaging/arch/) altındadır. Yerel kaynak arşivini `bash linux/packaging/arch/source-archive.sh` ile oluşturup bu klasörde `makepkg` çalıştırabilirsiniz. Paket üzerinden kurulumda mevcut oturuma kullanıcı erişimi için yukarıdaki `refresh-access.sh` komutunu çalıştırın. Teknik kullanım ayrıntıları [docs/README.md](docs/README.md) dosyasındadır.

## CI ve bağımlılık güvenliği

Linux workflow'u [`.github/workflows/linux.yml`](../.github/workflows/linux.yml) konumundadır. Yalnızca ilgili Linux/paylaşılan kaynak değişikliklerinde çalışır; Windows projesini veya Windows derleme ayarlarını değiştirmez. Modül CI'da yalnızca derlenir, yüklenmez. Gerçek GitHub Actions çalışması commit/push sonrasında doğrulanmalıdır.

NuGet denetimi doğrudan ve geçişli paketler için açıktır. NU1900 gibi denetim bağlantı hataları ve güvenlik uyarıları hata olarak değerlendirilir; başarısız denetim başarılı güvenlik sonucu sayılmaz. `NuGetAudit=false` veya güvenlik uyarısı bastırma kullanılmaz. Tam komut:

```bash
cd linux
dotnet restore E-Helper.Linux.slnx --force --no-http-cache
dotnet list E-Helper.Linux.slnx package --vulnerable --include-transitive
```

Gerçek sonuçlar ve canlı donanım testi sınırları [VALIDATION.md](docs/VALIDATION.md) dosyasındadır.

## İnceleme güvenliği ve kanıt

Kurulum, CI ve PKGBUILD derleme/kontrol aşamalarında `AVALONIA_TELEMETRY_OPTOUT=1` ile Avalonia derleme telemetrisi kapatılır; .NET CLI telemetrisi de kapalıdır.
Elle derleme öncesinde de `export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1` kullanın. Paket eklemek/sürüm değiştirmek için lock dosyaları bilinçli olarak güncellenir; normal kurulum ve CI `--locked-mode` kullanır. NuGet kaynağı yalnızca açıkça eşlenmiş nuget.org'dur.

Root aşaması validator ve tam payload hash'lerini sudo öncesinde alır, dosyaları root-özel snapshot'a dondurur. Sonrasında sürücü, Makefile, DKMS, udev ve root yardımcıları repo klasöründen tekrar okunmaz; kaldırma/erişim yardımcıları kurulu root-owned kopyadan çalışır. Aynı 1.0.1 sürümünde DMI daraltması varsa eski DKMS cache'i yeniden derlenir; bu disk derlemesidir, zorla modül yükleme değildir. `--reload-driver` etkin/kurulu srcversion farklılığını da denetler. Paket sürücüsünün DMI listesi de aynı üç tam model/BIOS girdisiyle sınırlıdır.

Yerel Arch arşivini gerçek Git checkout'unda `bash linux/packaging/arch/source-archive.sh` ile üretin. Yalnızca seçilen Git ağacı `git archive` ile alınır; takip edilmeyen `.env`, `.ssh` veya yerel kayıtlar eklenmez. Arşivin gerçek SHA-256'sı yanındaki `.sha256` dosyasına yazılır ve PKGBUILD bunu doğrular; eksik/bozuk checksum ile derleme başlamaz. Yayınlanmış release URL/hash sabitlemesi maintainer tarafından release hazırlanırken yapılır.

[Güncel tek doğrulama tablosu](docs/VALIDATION.md) ve [gerçek cihaz kanıtı komutları](docs/EVIDENCE.md) mevcut testlerle eksik fiziksel kayıtları ayrı gösterir. Soğuk açılış yapılmadıysa yapılmadı olarak kalır.

Kurulum ve kaldırma, hedef dosyalardaki hardlink bağlantılarını da reddeder; bu durumda dosyalar korunur ve işlem açıklayıcı hatayla durur.

GPU kullanımının sürekli %0 görünmesi: yalnızca her üç saniyedeki anlık NVML
okuması kısa GPU hareketlerini kaçırabiliyordu. Desteklenen NVIDIA sürücülerinde
`nvmlDeviceGetSamples` tamponundaki yeni örneklerin ortalaması gösterilir.
Ek servis/thread veya daha sık donanım taraması eklenmez. Tooltip ölçümün
ortalama olduğunu belirtir; %1 altı hareket sıfıra yuvarlanmaz. Tampon API'si
kullanılamazsa `nvmlDeviceGetUtilizationRates` anlık okumasına dönülür. İki okuma
da başarısızsa çizgi gösterilir, eski değer veya tahmini yüzde kullanılmaz.
