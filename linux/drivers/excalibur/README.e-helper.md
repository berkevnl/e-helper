# Ayrı Excalibur WMI kernel modülü

Kaynak: [thekayrasari/excalibur](https://github.com/thekayrasari/excalibur)

Başlangıç revizyonu: `ec785aecc0c191c03e580b369542209517a432e2`.
Özgün `excalibur.c` SHA-256:
`200017cfeabc3345439cb97c28c4db1d422a6beeddb72db06413ffc9629b5737`.
Bu hash artık değiştirilmiş yerel dosyanın hash'i değildir.

## Yerel bakım sürümü: 1.0.1

- G770/CP231 için cihaz sahibinin RGB, parlaklık, RPM ve güç planı doğrulamasına
  dayanan açık DMI girdisi eklendi. Firmware komutları ve sayısal değerleri aynı.
- DMI eşleşmeleri tam eşleşme kullanır. Bilinmeyen cihaz/BIOS için tahmin edilen
  fan endian varsayımıyla devam edilmez; probe `-ENODEV` döner.
- Bütün değiştirilebilir bölge durumları ve hwmon işlemleri cihaz mutex'iyle
  korunur. WMI yardımcıları kilidin tutulduğunu lockdep ile doğrular.
- Bütün sürücü örneklerinin paylaştığı ikinci mutex, firmware posta kutusunu
  korur. İki aşamalı okuma isteği ve yanıtı tek transaction'dır; RGB ve güç planı
  yazmaları araya giremez. Kilit sırası yalnızca **cihaz durumu → posta kutusu**.
  Yardımcılar cihaz kilidini tekrar almaz. Firmware veya başka bağımsız bir
  sürücünün davranışı bu kilitle yönetilemez.
- Uyuyabilen WMI parlaklık işlemleri `brightness_set_blocking` kullanır;
  bloklamayan LED callback'i içinde mutex/WMI çalıştırılmaz. Getter yalnızca
  atomik sürücü önbelleğini okur, donanıma erişmez.
- Klavye parlaklığı her bölgenin önbellekteki rengini/modunu koruyarak gönderilir.
  Firmware hataları bloklayan callback üzerinden kernel LED çekirdeğine döndürülür.
  Standart `brightness` sysfs yazması işi kuyruğa alabilir; bu dosyanın başarılı
  yazılması firmware onayı değildir. Uygulama yalnızca kuyruk kabulünü bildirir. Kısmi başarı fiziksel olarak geri alınamaz; hata bildirilir
  ve son kabul edilen ortak parlaklık önbellekte tutulur. Fiziksel LED okuması yoktur.
- Renk/mod işlemi başarısızsa önerilen değer önbelleğe başarılı durum olarak yazılmaz.
- DKMS sürümü 1.0.1; eski 1.0.0 kaynak dizini üzerine yazılmaz. Çalışmakta olan
  eski modül kendiliğinden kaldırılmaz/yüklenmez. Yükleyici eski modülün aktif
  olduğunu saptarsa yeni sürüm için yeniden başlatma gerektiğini açıkça bildirir.

Bu modül yeni WMI komutu veya ham EC erişimi eklemez. Upstream'deki root-only
`raw` debug niteliği korunur, fakat uygulama bunu kullanmaz ve erişim politikası
bu niteliğe kullanıcı yetkisi vermez.

## Derleme ve kurulum

Depo kökünde:

```bash
bash linux/install.sh --check
bash linux/install.sh --build-only
bash linux/install.sh
```

İlk ikisi modülü yüklemez. Kurulum normal kullanıcı tarafından açıkça başlatılır;
DKMS ve yükleme aşaması sudo ister. GUI root olarak çalıştırılmaz. Uygun kernel
başlıkları gerekir. İmza zorlaması, lockdown veya EAC kısıtlamaları aşılmaz.

Bu bakım sürümü derlenip mock WMI yarış testlerine alınmıştır. Yeni modül bu
incelemede canlı cihaza yüklenmemiştir; lockdep/KASAN ile gerçek kernel stres
testi ve fiziksel RGB testi yapılmış gibi sunulmaz. Cihaz sahibinin önceki
sürücü hakkındaki doğrulaması, bu yeni binary'nin fiziksel testi değildir.

Standart LED kuyruğunun davranışı [Linux LED class kaynağında](https://github.com/torvalds/linux/blob/master/drivers/leds/led-class.c) ve [LED core kaynağında](https://github.com/torvalds/linux/blob/master/drivers/leds/led-core.c) görülebilir. Sürücü callback hata dönüşü ile kullanıcı alanına eşzamanlı firmware onayı birbirine karıştırılmaz. Renk/mod sysfs işlemleri ise doğrudan sürücü hata dönüşünü verir.

## Lisans

Özgün telif bildirimleri ve lisans deklarasyonları korunur. MIT LICENSE ile
GPL-2.0-or-later SPDX/GPL v2 modül bildirimi arasındaki farklılık sürmektedir.
[Ayrıntılı kaynak incelemesi ve geliştiriciden açıklama gerekenler](../../docs/DRIVER-LICENSE.md).
