# Linux doğrulama durumu

Son güncelleme: 17 Aralık 2026. Bu belge tek güncel sonuç tablosudur; önceki
kontrol noktalarının “bekliyor” ifadeleri geçerli sonuçların yerine kullanılmaz.
Linux desteği deneyseldir. Test edilen cihaz Casper Excalibur G770 / CP231,
i5-12450H, RTX 3050 Laptop ve Arch tabanlı Linux / Hyprland'dir.

## Güncel sonuçlar

| Kontrol | Sonuç | Kanıt / sınır |
| --- | --- | --- |
| .NET Release derlemesi | Geçti | .NET 10 / Avalonia 12.2.1; 0 uyarı, 0 hata. |
| .NET testleri | Geçti | 121 kontrol: HAL, mock donanım, UI, tema, NVML, hata ve kaynak kapatma durumları. |
| Kurulum testleri | Geçti | 37 izole test: dosya koruma, snapshot hash/FD kopyası, symlink/hardlink, kaynak değişimi, izinler, telemetri/lock yapılandırması ve Git arşivi. |
| Kernel transaction testleri | Geçti | Gerçek fonksiyon gövdeleri pthread/mock WMI ile derlendi; 4 eşzamanlılık/hata kontrolü. Donanım testi değildir. |
| Kernel modülü | Geçti | 1.0.1, mevcut kernel başlıklarıyla W=1 derlemesi; yalnızca üç tam DMI girdisi. Sürüm numarası değiştirilmedi. |
| NuGet güvenlik denetimi | Geçti | Son taze --vulnerable --include-transitive denetiminde 5 projede bilinen açık yok. Yeni lock dosyalarıyla --locked-mode restore geçti. Denetim açık; NU1900–NU1905 bastırılmıyor. |
| Derleme gizliliği | Ayarlandı | Kurulum, paket build/check ve CI'da AVALONIA_TELEMETRY_OPTOUT=1; .NET CLI telemetrisi de kapalı. |
| Root snapshot sınırı | Otomatik test geçti | Validator ve bütün payload sudo öncesi hash'leniyor; root-özel FD tabanlı kopya doğrulanıyor. Sürücü/politika/root yardımcıları repo dosyalarından tekrar okunmuyor. Yeni root akışının cihazda yeniden denemesi bekleniyor. |
| Paket modeli | Sınırlandı | G770/CP221, G770/CP231, G870/CQ141. Diğer upstream DMI girdileri bu modülden çıkarıldı; komut/değer aralığı eklenmedi. |
| Kaynak arşivi | Test geçti | git archive yalnızca seçilen Git ağacını dışa aktarır; takip edilmeyen .env/.ssh test dosyaları dışarıda kaldı. Gerçek SHA-256 sidecar doğrulanıyor; SKIP kullanılmıyor. |
| Arch paketi | Geçti | Güncel Git ağacının checksum doğrulamalı temiz makepkg derlemesi, 37 Python/4 driver/108 .NET kontrolü ve paket oluşturma başarılı; sisteme kurulmadı. |
| GitHub Linux CI | Önceki kod geçti; yeni koşu bekliyor | [557cdcf koşusu](https://github.com/naevui/e-helper/actions/runs/49572148827) başarılı. Son değişiklikler için yeni koşu ve upstream maintainer onayı henüz yok. |
| Windows kaynakları | Değişmedi | Paylaşılan/Windows uygulaması değiştirilmedi; main'in belge ve Windows workflow dosyaları olduğu gibi alındı. |
| Kullanıcının 1.0.1 kurulumu ve hot reload | Doğrulandı | Kullanıcı terminalinde DKMS kurulumu ve normal modprobe kaldır/yükle sonrasında 1.0.1 görüldü. Bu, aşağıdaki eski binary'ye aittir; son DMI daraltmasının binary kanıtı yeniden alınmalıdır. |
| Gerçek fan/sensör okuma | Doğrulandı | CLI isMock=false; CPU/GPU fanı 3593/3796 RPM örneği, geçerli model/BIOS, dört bölge ve sekiz mod algılandı. Değerler sabit hedef değil anlık okumadır. |
| Gerçek dGPU okuma | Doğrulandı | NVML ile RTX 3050 Laptop'tan 49°C ve %5 örneği. Sıfır yalnızca başarılı sıfır ölçümünde gösterilir; başarısız ölçüm eski değerle doldurulmaz. |
| RGB renk / parlaklık / efekt | Kullanıcı doğruladı; kayıt eksik | Cihaz sahibi çalıştığını açıkça bildirdi. Zaman damgalı fiziksel klavye videosu/fotoğrafı henüz eklenmedi. |
| Güç planı değişimleri | Kullanıcı doğruladı; kayıt eksik | Çalıştığı bildirildi; her plan için pwm1 çıktısı ve zaman damgalı video henüz eklenmedi. |
| Kaldırma / izinleri geri alma | Kullanıcı doğruladı; çıktı eksik | Çalıştığı bildirildi; uninstall çıktısı ve sonrasındaki root sahipliği/izin çıktısı henüz eklenmedi. |
| Soğuk açılış / reboot | Yapılmadı | Hot reload bunun yerine sayılmıyor. |
| Son daraltılmış DMI binary'sinin fiziksel testi | Yapılmadı | Yeni paket/snapshot akışıyla yeniden kurulum, srcversion/hash ve fiziksel kayıt gerekiyor. |
| Farklı cihaz/BIOS/dağıtım | Yapılmadı | CP221/CQ141 kaynakta izinli olmakla birlikte bu cihazda fiziksel test edilmedi. |
| Gerçek kernel lockdep/KASAN stresi | Yapılmadı | Mock transaction testlerinden bu sonuç çıkarılmaz. |

## Kanıtlar

### Cihaz kimliği ve sürüm

Önceki salt okunur kontroller G770/CP231, kernel 7.3.8-arch1-1 ve etkin 1.0.1'i
doğruladı. Önceki binary'nin srcversion değeri `B2E3F4C19E8AA1BB5D30B71` idi.
Bu incelemede sürüm numarası aynı tutuldu fakat DMI listesi daraltıldı. Bu yüzden
eski sürüm metni tek başına yeni binary'nin testi değildir; yeni `ehelper_policy`
(`exact-dmi-3`), dosya SHA-256'sı ve etkin/kurulu srcversion eşleşmesi kaydedilmelidir.

Yeni komut dökümü: **Henüz eklenmedi.** [Kanıt toplama kılavuzu](EVIDENCE.md).
Çıktılarda kişisel veri gizlenmeli; sayısal sahiplik kimlikleri ve gerçek exit
kodları korunmalıdır. Namespace içinden UID'lerin farklı görünmesi host'taki
root izinlerini kanıtlamak için kullanılmaz; sahibi normal terminalden toplar.

### Çalışırken kayıt

**Kayıt yok.** Önceki “çalıştı” beyanı saklanır; zaman damgalı kayıt varmış gibi
sunulmaz. Fiziksel klavyeyi ve terminalde tarih/pwm1/fan değerlerini gösteren
kısa video veya fotoğraf bağlantısı kullanıcı tarafından eklenmelidir.

### Geri alma / kaldırma

**Ham komut çıktısı yok.** Kullanıcı çalıştığını doğruladı; yeni doğrulanmış
kurulumun kaldırılması ve sonrasında color/mode/brightness/pwm1 sahipliğinin
root'a dönmesi ayrıca çıktı ile kaydedilmelidir. `raw`, root'a ait 0200 kalmalıdır.

### Testi yapan kişi

Fiziksel RGB/parlaklık/efekt, güç planı ve kaldırma doğrulaması PR yazarının
kendi G770/CP231 cihazında bildirdiği sonuçlardır. AI aracı kodu, mock testleri ve
salt okunur sensör kontrollerini yürüttü; fiziksel görüntü/soğuk açılış uydurmadı.

## Sınırlamalar ve lisans

Elle fan hedefi/eğrisi ile mevcut olmayan şarj sınırı arayüzleri kullanılamaz.
LED durumları fiziksel okuma değildir. Standart brightness sysfs, bloklayan
callback'i kuyruğa alabilir; başarı dönüşü eşzamanlı firmware onayı diye sunulmaz.

Kurulum dosyaları ve DKMS işlemi global atomik bir transaction değildir. Hata
başarısızlık olarak bildirilir; kullanıcı değişiklikleri sessizce ezilmez. Yeni
snapshot/telemetri/lock/DMI değişiklikleri yeni fiziksel test kaydı gerektirir.

[Özgün sürücünün lisans farklılığı](DRIVER-LICENSE.md) hâlâ açıklama bekliyor:
[upstream issue #20](https://github.com/thekayrasari/excalibur/issues/20).
Özgün lisans ve telif bildirimleri korundu. Yayınlanmış Linux release arşivi
henüz yok; ilk release hazırlanırken maintainer yayımlanan URL ve checksum'ı
release PKGBUILD'ında sabitlemelidir. Yerel Git arşivi checksum ile doğrulanır.

## 17 Aralık kurulum kontrolü

Kurulu hedef ve manifest hardlink'leri artık kurulum/kaldırma ön kontrolünde
reddediliyor. İki regresyon testi, reddedilince diğer dosyaların ve dışarıdaki
hardlink içeriğinin değişmediğini doğruluyor. Testler izole, yetkisiz DESTDIR
kullanır. Gerçek sistemde sudo bu asistan oturumunun NoNewPrivs kısıtına
takıldığından son root kurulum/kaldırma akışı çalıştırılmadı.

Ayrıca gerçek 74 dosyalık publish payload'ı ile root olmayan geçici DESTDIR'de
snapshot doğrulama, kurulum, üzerine güncelleme, sürücüyü koruyarak kaldırma,
yeniden kurulum ve tüm yönetilen dosyaları kaldırma geçti. DKMS ya da gerçek
sysfs izinleri değiştirilmedi. Tam --build-only ve temiz makepkg derlemesi geçti.

## 17 Aralık GPU kullanım düzeltmesi

Gerçek karşılaştırmada eski üç saniyelik anlık .NET okumaları dört kez %0
verirken aradaki nvidia-smi okumalarında %4–6 görüldü. RTX 3050'de belgelenmiş
salt okunur nvmlDeviceGetSamples arayüzü destekleniyor. Yeni backend aynı
sorgulama aralığında sürücü tamponundaki yeni GPU örneklerinin ortalamasını
alır; ayrı thread, servis veya daha sık sysfs taraması eklenmedi.

Gerçek .NET watch çıktısında sırasıyla %1,6, %2,1875, %2,3125 ve %1,8667
örnek ortalamaları okundu. Bunlar nvidia-smi'nin anlık yüzdesiyle aynı ölçüm
aralığı değildir. Tooltip bu farkı belirtir. %1 altındaki pozitif kullanım
sıfıra yuvarlanmaz. Tampon yoksa gerçek anlık API'ye dönülür; bütün okumalar
başarısızsa eski değer veya uydurma sıfır kullanılmaz.

.NET derlemesi 0 uyarı/0 hata ve 121 kontrol geçti. Yeni regresyonlar kısa
hareket, tüketilmiş örneği tekrar göstermeme, ABI boyutu, eksik API,
geçersiz/gelecek zamanlı örnekler, başarısız fallback ve küçük pozitif değerleri
kapsıyor. 37 kurulum ve 4 transaction testi de geçti. Bu GPU değişikliğiyle
Arch paketi yeniden derlenmedi; önceki temiz paket koşusu kurulum düzeltmesini
kapsıyordu. Sistem kurulumuna/root dosyalarına yazılmadı.
