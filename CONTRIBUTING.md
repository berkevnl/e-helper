# E-Helper'a katkı

E-Helper, Casper Excalibur laptopları için hafif, açık kaynak (GPL-3.0) bir donanım kontrol aracıdır. Katkılarınız için teşekkürler. Bu belge, bir değişikliğin hızlı ve güvenle incelenip birleştirilebilmesi için nelere dikkat edilmesi gerektiğini anlatır.

AI aracıyla (Claude Code, Copilot, Codex vb.) çalışıyorsanız önce [AGENTS.md](AGENTS.md) dosyasını okutun.

## Projenin ilkeleri

Her katkı bu ilkelere göre değerlendirilir:

1. **Hafiflik.** Arka plan servisi yok, sürekli çalışan ağır döngü yok, ağır bağımlılık yok. Tray'de birkaç MB RAM hedefi korunur.
2. **Gizlilik.** Telemetri yok. Uygulama kendiliğinden kullanıcı verisi göndermez. Bağımlılıklar da (derleme sırasında bile) veri göndermemelidir.
3. **Donanım güvenliği.** Gerçek EC/WMI yazımları donanımı etkiler. Yazılan her değer doğrulanır, yeni bir donanım komutu eklenmez ya da genişletilmez; kanıtsız donanım iddiası kabul edilmez.
4. **Şeffaflık.** Yapılan her şey PR'da görülebilir olmalı: ne değişti, neden, nasıl doğrulandı.

## Depo yapısı

Tek depo, tek `main` dalı vardır.

| Dizin | İçerik | Sorumlu |
| --- | --- | --- |
| `src/EHelper/` | Windows uygulaması (C# / .NET 8, WPF + WinForms, WMI) | Maintainer |
| `linux/` | Deneysel yerel Linux portu (.NET / Avalonia, kernel modülü, kurulum betikleri). PR #2 birleşince depoya gelir. | Linux bakımcısı |
| `.github/workflows/` | CI (Windows derleme kontrolü; Linux CI PR #2 ile gelir) | Maintainer |
| `scripts/`, `certs/`, `docs/` | Derleme/imza betikleri, sertifika, görseller | Maintainer |

`src/EHelper/` altındaki şu dosyalar Linux projesi tarafından **doğrudan derlenir**: `Core/` (HardwareDetector hariç), `Config/AppSettings.cs`, `Hardware/Casper/ExcaliburSmi.cs`, `Services/LocalizationManager.cs`. Bunlardan birini değiştirirseniz Linux derlemesinin bozulup bozulmadığını kontrol edin ve PR'da belirtin.

Windows ve Linux sürümleri ayrı sürüm numaralarıyla (`vX.Y.Z` ve `linux-vX.Y.Z`) yayınlanır. Release'leri yalnızca maintainer yayınlar.

## Katkı akışı

1. **Büyük bir değişiklik düşünüyorsanız önce bir issue açın.** Yeni donanım komutu, yeni bağımlılık, mimari değişiklik ya da yeni platform bu kapsamdadır.
2. Depoyu fork edin, `main`'den bir dal açın. Dal adı kısa ve anlamlı olsun (`fix/fan-read-timeout`, `docs/readme-linux`).
3. **Küçük, tek amaçlı PR'lar** gönderin. Biçim düzeltmesi ile özellik aynı PR'da olmasın.
4. PR'ı açarken **PR şablonunu eksiksiz doldurun** ([.github/pull_request_template.md](.github/pull_request_template.md)). Uygulanmayan maddeleri silmek yerine "Uygulanamaz" yazın.
5. CI'ın geçmesini bekleyin. Fork'tan gelen ilk PR'larda maintainer'ın workflow'u onaylaması gerekir, bu normaldir.
6. İnceleme geri bildirimlerini aynı dalda yeni commit olarak ekleyin. İnceleme sırasında force-push yapmayın.
7. PR'ı yalnızca maintainer birleştirir.

Commit mesajları kısa ve öneklidir: `fix:`, `feat:`, `docs:`, `ci:`, `refactor:`. Türkçe ya da İngilizce yazılabilir.

## Derleme ve doğrulama

Windows (depo kökünde):

```powershell
dotnet build E-Helper.slnx -c Release
```

Windows tarafında otomatik test paketi yoktur; CI yalnızca derlemeyi doğrular. Bu yüzden davranış değişikliklerini elle ve mümkünse `Hardware/Simulation` sağlayıcısıyla (gerçek EC'ye yazmadan) sınayın. Neyi nasıl sınadığınızı PR'a yazın.

Linux (`linux/` dizininde, Linux portu `main`'e birleştikten sonra): ayrıntılar `linux/README.md` içindedir. Özet:

```bash
cd linux
dotnet build E-Helper.Linux.slnx -c Release -m:1 -p:UseSharedCompilation=false
dotnet run --project tests/EHelper.Tests -c Release --no-build
python3 tests/test_installation.py
python3 tests/test_driver.py
```

Linux uygulamasını ve CLI'yi donanımsız denemek için `--mock` kullanın.

## Kurallar

### Bağımlılık

- Yeni NuGet paketi eklemek ayrıca gerekçelendirilir: neden gerekli, boyutu, lisansı, derleme sırasında ya da çalışırken ağ erişimi yapıp yapmadığı, bilinen güvenlik açığı olup olmadığı.
- Paket sürümleri sabit kalır. Linux tarafında NuGet denetimi (`NuGetAudit`) açık kalır ve kapatılmaz, uyarılar bastırılmaz.
- Derleme sırasında veri gönderen paketler için gerekli opt-out ayarlanır (örneğin Avalonia için `AVALONIA_TELEMETRY_OPTOUT=1`). Kurulum betiği, CI ve paket betiği bunu sağlar.

### Donanım

- Yeni bir WMI/EC komutu ya da değer aralığı eklemeden önce issue açın.
- Yazılan değerler uygulama içinde sınırlandırılır ve doğrulanır. Geri okuma mümkünse yazma sonrası geri okunur.
- Ham EC erişimi, belgelenmemiş komutlar ve "deneme yanılma" amaçlı yazmalar kabul edilmez. Debug amaçlı yollar yalnızca root'a açık kalır ve uygulama bunları kullanmaz.
- Test edilmemiş bir model için destek eklemeyin. Model/BIOS eşleşmesi tam eşleşme olmalıdır.

### Kurulum ve izinler (özellikle Linux)

- Root ile çalışan kod en küçük kapsamda kalır: yalnızca izinli yollara yazar, symlink/hardlink/özel dosyaları reddeder, kullanıcı tarafından değiştirilmiş dosyayı sessizce ezmez.
- Root'un çalıştırdığı ya da derlediği her dosya (betikler, sürücü kaynağı, udev kuralları) kullanıcının yazabildiği çalışma dizininden değil, doğrulanmış kopyadan kurulur.
- Verilen izin kapsamı (hangi dosya, hangi kullanıcı) belgede açıkça yazılır ve kaldırıldığında geri alınır.
- GUI hiçbir zaman root olarak çalışmaz.

### Belgeler ve çeviri

- Kullanıcıya görünen bir değişiklik yapıyorsanız `README.md` (Türkçe, ana) ve `README_en.md` birlikte güncellenir.
- Uygulama metinleri TR/EN birlikte eklenir.
- Doğrulanmamış bir şeyi "çalışıyor" diye yazmayın. Test edilmediyse belgede "test edilmedi" olarak kalır.

### Sürüm ve release

- Sürüm numarası yalnızca `src/EHelper/EHelper.csproj` içindedir. Katkı PR'ları sürümü değiştirmez.
- Tag, release notu ve site güncellemesi maintainer'a aittir.

## Donanım değişikliği ve test kanıtı

Donanıma yazan, sürücüyü, kurulumu ya da izinleri etkileyen bir PR gerçek cihaz kanıtı içermelidir. "Çalışıyor" ifadesi yeterli değildir. Kanıtı PR'a ya da ilgili doğrulama belgesine ekleyin (kullanıcı adı, seri numarası, MAC adresi gibi bilgileri gizleyin):

1. **Cihaz kimliği:** üretici, model, BIOS sürümü, işletim sistemi (Windows sürümü ya da Linux kernel).
2. **Çalıştırılan sürüm:** hangi commit/derleme. Windows'ta E-Helper sürümü ve derlemenin `sha256` değeri; Linux'ta modülün sürümü ve `sha256sum` çıktısı.
3. **Gerçek çıktılar:** yapılan değişikliğe ait gerçek çıktılar. Windows'ta uygulamanın günlük (log) çıktısı, okunan EC/WMI değerleri ve arayüz görüntüsü; Linux'ta komut çıktıları (okuma değerleri, `ls -l` ile izinler, `dmesg` satırları).
4. **Çalışırken kayıt:** zaman damgalı kısa ekran kaydı ya da fotoğraf (ışık, güç planı, fan devri değişimi).
5. **Geri alma:** kaldırma ya da eski hâle dönüşün çalıştığına dair çıktı.
6. **Yapılmayanlar:** soğuk açılış testi, farklı model, farklı dağıtım gibi test edilmeyen her şey açıkça "yapılmadı" diye yazılır.
7. **Testi yapan kişi:** testi yapan başka biriyse o kişi PR'a kısa bir yorumla doğrular.

CI yeşil olması gerçek donanım davranışını kanıtlamaz; CI yalnızca derlemeyi ve sahte donanımlı testleri doğrular.

## İnceleme ölçütleri

İnceleyen kişi sırayla şunlara bakar:

1. **Kapsam:** PR tek amaçlı mı, açıklamadaki dosyalar dışında bir şeye dokunuyor mu?
2. **Gizlilik ve ağ:** yeni ağ çağrısı, telemetri, güncelleme ya da veri toplama var mı?
3. **Bağımlılık:** yeni paket var mı, gerekçeli mi, güvenlik denetiminden geçiyor mu?
4. **Donanım ve izin:** yeni yazma yolu, izin ya da root ile çalışan kod var mı, doğrulanmış mı?
5. **Ortak dosyalar:** Windows ile Linux'un paylaştığı dosyalar değişti mi, iki tarafın derlemesi sağlandı mı?
6. **Kanıt:** iddia edilen her şey için çıktı, kayıt ya da test var mı?
7. **Belgeler:** TR/EN README, uygulama metinleri ve ilgili belgeler güncel mi?
8. **CI:** workflow yeşil mi? Workflow değiştiyse tam farkı okundu mu?

## Güvenlik açığı bildirimi

Bir güvenlik açığı bulduysanız, ayrıntıları herkese açık bir issue ya da PR'a yazmadan önce maintainer ile özel olarak iletişime geçin. Ayrıntıları yalnızca düzeltme yayınlandıktan sonra paylaşın.

## AI ile katkı

AI araçları (Claude Code, Copilot, Codex vb.) kullanılabilir, ancak:

- Araç kodlamaya başlamadan önce [AGENTS.md](AGENTS.md) ve bu belgeyi okumalıdır.
- PR açıklamasında AI kullanıldığı ve neyin insan tarafından doğrulandığı yazılmalıdır.
- AI'nin ürettiği ama sizin çalıştırmadığınız bir test, doğrulanmış sayılmaz.
- Sorumluluk, PR'ı açan kişidedir.

## Lisans

Katkılarınız GPL-3.0 lisansı altında yayınlanır. Üçüncü taraf kod (örneğin Linux'ta kullanılan Excalibur WMI sürücüsü) kendi lisans bildirimini korur. Lisansı belirsiz kod eklemeyin; kaynağı ve lisansı PR'da belirtin.
