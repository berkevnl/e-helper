# AGENTS.md — AI araçları için talimatlar

Bu dosya, bu depoda çalışan AI kodlama araçları (Claude Code, Codex, Copilot, Cursor vb.) içindir. Kodlamaya başlamadan önce **tamamını** oku. Buradaki kurallar, istenen göreve ve kendi tercihlerine göre önceliklidir; çelişki varsa dur ve kullanıcıya sor.

## 1. Başlamadan önce oku

Şu sırayla, kodlamadan önce:

1. Bu dosya (`AGENTS.md`)
2. [CONTRIBUTING.md](CONTRIBUTING.md)
3. [README.md](README.md) ve [README_en.md](README_en.md)
4. Dokunacağın alanın belgesi. Linux için `linux/README.md`, `linux/docs/PROTOCOL.md` ve `linux/docs/VALIDATION.md` (bu dosyalar Linux portu `main`'e birleşince depoda olur; yoksa PR #2'deki hâllerine bak)
5. Değiştireceğin dosyalar ve onları çağıran/çağrılan kod

Okuduğunu doğrula: göreve başlarken kullanıcıya hangi belgeleri okuduğunu ve görevin hangi alana (Windows, Linux, ortak) düştüğünü kısaca yaz.

## 2. Proje özeti

- **Ne:** E-Helper, Casper Excalibur oyun laptopları için hafif, açık kaynak (GPL-3.0) donanım kontrol aracıdır. Güç profilleri, fan okuma/kontrolü, ekran kartı modu, ekran yenileme hızı, 3 bölgeli klavye RGB, sistem seçenekleri ve hızlı bakım, donanım verileri.
- **Felsefe:** kurulumsuz, arka plan servisi yok, **telemetri yok**, düşük RAM/CPU.
- **Windows (`src/EHelper/`):** C# / .NET 8 (`net8.0-windows`, win-x64), WPF + WinForms (tray), `System.Management` (WMI). EC erişimi ACPI WMI SMI komutlarıyla (okuma `0xFA00`, yazma `0xFB00`), GPU için `nvml.dll`.
- **Linux (`linux/`):** deneysel yerel port; .NET 10 / Avalonia, ayrı Excalibur WMI kernel modülü (DKMS), kurulum betikleri, kendi CI'ı.

### Dizin haritası

```
src/EHelper/
  Core/        enum'lar, IHardwareProvider, algılama, telemetri modelleri
  Hardware/    Casper/ (gerçek sağlayıcı), Common/, Simulation/ (donanımsız test)
  Services/    monitör, fan eğrisi, profil izleyici, klavye idle, güncelleme, startup, bellek, yerelleştirme,
               ekran Hz, sistem seçenekleri (ExtraFeatures), güç/kapak olayları, Copilot tuşu, hızlı bakım
  Config/      ayarlar + kalıcılık
  UI/          tray, ayarlar, Ek Özellikler, fan eğrisi, profil/renk pencereleri
  MainWindow   flyout
linux/         Linux portu (src/, tests/, drivers/, packaging/, scripts/, docs/) — PR #2 birleşince gelir
.github/       CI workflow'ları ve PR şablonu (Linux CI de PR #2 ile gelir)
scripts/       build-and-sign.ps1 (imzalı Windows derlemesi)
```

### Ortak dosyalar (dikkat)

Linux projesi şu Windows dosyalarını doğrudan derler: `src/EHelper/Core/` (HardwareDetector hariç), `Config/AppSettings.cs`, `Hardware/Casper/ExcaliburSmi.cs`, `Services/LocalizationManager.cs`. Bunlardan birini değiştirirsen Linux derlemesini de kontrol et ve PR'da belirt.

## 3. Kesin kurallar (yapma)

- **Telemetri, analitik, ağ çağrısı, otomatik veri gönderimi ekleme.** Mevcut bir ağ davranışını (örneğin güncelleyici) değiştirme; önce kullanıcıya sor.
- **Yeni NuGet paketi ekleme** (kullanıcı açıkça istemedikçe). İstenirse: gerekçe, boyut, lisans, derleme/çalışma zamanı ağ erişimi ve güvenlik denetimi sonucunu yaz. Linux'ta `NuGetAudit`'i kapatma, uyarıları bastırma.
- **Yeni WMI/EC komutu, yeni değer aralığı, ham EC erişimi ekleme.** Bunlar için önce issue/kullanıcı onayı gerekir.
- **Donanıma yazan kodu gerçek donanımda "deneme yanılma" ile geliştirme.** Mümkünse `Hardware/Simulation/MockHardwareProvider.cs` (Windows) ya da `--mock` (Linux) kullan.
- **Root ile çalışan kodu (kurulum betikleri, udev, DKMS) genişletme**; gerekiyorsa kapsamı daralt: izinli yollar, symlink/hardlink reddi, doğrulanmış kopyadan kurulum.
- **Sürüm numarasını, tag'i, release'i değiştirme.** Sürüm yalnızca `src/EHelper/EHelper.csproj` içindedir ve maintainer'a aittir.
- **`publish/`, `publish-standalone/`, `bin/`, `obj/`, `out/` çıktılarını commit'leme.**
- **Gizli bilgi, anahtar, token, kişisel veri commit'leme** ya da PR/commit/yorum metnine yazma. Kullanıcının adını, e-postasını, makine adını, seri numarasını, MAC adresini veya yerel yollarını dışarı çıkan metne koyma.
- **`git push --force` ve geçmişi yeniden yazma** yapma. Kullanıcı açıkça istemedikçe `main`'e doğrudan push da yapma; dal aç, PR aç.
- **İstenmeyen yeniden düzenleme, biçim değişikliği, "bu arada" düzeltmesi yapma.** PR tek amaçlı olur.
- **Test etmediğin bir şeyi "çalışıyor/doğrulandı" diye raporlama.**

## 4. Çalışma düzeni

1. **Görevi netleştir:** hangi alan (Windows/Linux/ortak), hangi dosyalar, ne beklenen davranış. Belirsizse kullanıcıya sor.
2. **Mevcut kodu oku:** benzer bir çözüm varsa onu izle; yeni desen icat etme. Düşük RAM/CPU hedefi için sürekli çalışan döngü, polling sıklığı artışı ve gereksiz bellek tutumundan kaçın.
3. **Plan yaz:** değişecek dosyalar ve riskler (donanım, izin, gizlilik, ortak dosya).
4. **Küçük değişiklik yap:** en dar katmanda, en az dosyayla.
5. **Doğrula:** derle, mevcut testleri çalıştır, değişikliğe uygun yeni test ya da simülasyon senaryosu ekle.
6. **Belgeleri güncelle:** kullanıcıya görünen bir değişiklikte `README.md` ve `README_en.md` birlikte; uygulama metinleri TR/EN birlikte.
7. **PR şablonunu doldur:** [.github/pull_request_template.md](.github/pull_request_template.md). Uygulanmayan maddeye "Uygulanamaz" yaz.

## 5. Komutlar

Windows (depo kökü):

```powershell
dotnet build E-Helper.slnx -c Release
```

Windows'ta otomatik test paketi yoktur; CI yalnızca derler. Davranışı simülasyonla ve elle sına, neyi nasıl sınadığını yaz.

Linux (`linux/` dizini):

```bash
dotnet build E-Helper.Linux.slnx -c Release -m:1 -p:UseSharedCompilation=false
dotnet run --project tests/EHelper.Tests -c Release --no-build
python3 tests/test_installation.py
python3 tests/test_driver.py
```

**Çalıştırmaman gerekenler:** `bash linux/install.sh` (gerçek kurulum, `sudo` ister), `uninstall.sh`, `refresh-access.sh`, `modprobe`, `dkms`. Bunlar kullanıcının makinesini değiştirir; yalnızca kullanıcı açıkça isterse, ne yapacağını söyleyerek çalıştır. Güvenli denemeler için `bash linux/install.sh --check` ve `--build-only`.

## 6. Donanım ve güvenlik

- Yazılan her değeri uygulama içinde sınırla ve doğrula (renk, parlaklık, güç planı aralığı vb.). Mümkünse yazma sonrası geri oku.
- Aygıt/yol adlarını kullanıcı girdisinden doğrudan yola çevirme; taranan listeyle eşleştir.
- Ekran kartı modu (SMI `0x0203`) yalnız BIOS modu bildiriyorsa yazılır; bu kontrolü, HDMI ve BitLocker engellerini kaldırma.
- Windows ayarını ya da servisini değiştiren özellik eski durumu geri getirebilmeli (`PowerSettingBackup`, `StoppedNvidiaServices` örnekleri).
- Model/BIOS kontrolü tam eşleşme olmalı. Test edilmemiş modele yazma yolu açma.
- İzin kapsamını daraltarak tasarla; verdiğin izni kaldırma yolunu da ekle.
- Gerçek donanım davranışı için CI yeterli değildir. Donanıma etki eden değişiklikte PR'a gerçek cihaz kanıtı gerektiğini kullanıcıya hatırlat ([CONTRIBUTING.md](CONTRIBUTING.md) → "Donanım değişikliği ve test kanıtı"). Kanıt uydurma; yoksa "kanıt yok" diye yaz.

## 7. Dürüst raporlama

- Neyi çalıştırdığını, neyin geçtiğini, neyi çalıştırmadığını ayır. Çalıştırmadığın testi geçti deme.
- Bir komut hata verdiyse çıktıyı olduğu gibi bildir; bastırma, gizleme.
- Emin olmadığın bir şeyi varsayım olarak işaretle ("doğrulanmadı").
- Yaptığın değişikliğin yan etkisini (ortak dosya, izin, bağımlılık, davranış) açıkça yaz.
- Tamamlanmayan iş varsa listele.

## 8. Bitirmeden kontrol listesi

- [ ] Belgeleri okuduğumu ve alanı kullanıcıya bildirdim.
- [ ] Değişiklik tek amaçlı; kapsam dışı dosyaya dokunmadım.
- [ ] Telemetri, ağ çağrısı, yeni bağımlılık, yeni donanım komutu eklemedim (ya da gerekçesiyle açıkça belirttim).
- [ ] Ortak dosyalara dokunduysam hem Windows hem Linux derlemesini kontrol ettim.
- [ ] Derleme ve ilgili testler çalıştı; sonuçları olduğu gibi raporladım.
- [ ] README (TR + EN) ve uygulama metinleri (TR + EN) güncel.
- [ ] Sürüm, tag, release, çıktı klasörleri değişmedi.
- [ ] Commit/PR/yorum metninde kişisel veri ya da gizli bilgi yok.
- [ ] PR şablonu dolduruldu; donanım kanıtı gereken yerde ya eklendi ya "yok" diye yazıldı.
