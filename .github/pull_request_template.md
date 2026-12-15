<!--
Bu şablonu eksiksiz doldurun. Uygulanmayan maddeyi silmeyin, "Uygulanamaz" yazın.
Ayrıntılar: CONTRIBUTING.md. AI aracı kullandıysanız AGENTS.md'yi okuttuğunuzdan emin olun.
Yalnızca belge PR'larında Özet, Alan, Değişiklikler, Belgeler ve Sürüm bölümlerini doldurmanız yeterli; diğerlerine "Uygulanamaz" yazın.
(Windows) ve (Linux) etiketli maddeleri yalnızca değişikliğinizin dokunduğu platform için doldurun; diğer platforma "Uygulanamaz" yazın.
-->

## Özet

<!-- Tek-iki cümle: ne değişiyor ve neden? İlgili issue: #... -->

---

## Alan

- [ ] Windows (`src/EHelper/`)
- [ ] Linux (`linux/`)
- [ ] Ortak dosyalar (`Core/`, `AppSettings.cs`, `ExcaliburSmi.cs`, `LocalizationManager.cs`)
- [ ] CI / workflow (`.github/`)
- [ ] Yalnızca belge

---

## Değişiklikler

<!-- Maddeler hâlinde: hangi dosya/bileşen, ne yapıldı. Kapsam dışı hiçbir şeye dokunulmadığını belirtin. -->

---

## Ortak dosyalar

<!-- Ortak dosya değiştiyse: hangileri, Linux ve Windows derlemesi kontrol edildi mi? Değilse "Uygulanamaz". -->

---

## Gizlilik ve bağımlılık

- [ ] Telemetri, ağ çağrısı ya da otomatik veri gönderimi eklemedim. Mevcut ağ davranışını (örn. güncelleyici) değiştirmedim.
- [ ] Yeni bağımlılık (NuGet paketi vb.) eklemedim. (Eklediysem: gerekçe, boyut, lisans, ağ erişimi, güvenlik denetimi sonucu aşağıda.)
- [ ] Bağımlılıkların derleme sırasında veri göndermediğini kontrol ettim; gönderenler için opt-out ayarlı. (Linux/Avalonia: `AVALONIA_TELEMETRY_OPTOUT=1`)
- [ ] (Linux) `NuGetAudit` kapalı değil, uyarı bastırılmadı.

<!-- Bağımlılık detayı: -->

---

## Donanım ve izinler

- [ ] Yeni WMI/EC komutu, değer aralığı ya da ham erişim eklemedim.
- [ ] Yazılan değerler sınırlandırılıp doğrulanıyor; mümkünse yazma sonrası geri okunuyor.
- [ ] Yükseltilmiş yetkiyle çalışan kodun kapsamı değişmedi. (Değiştiyse: hangi dosya, hangi kullanıcı, nasıl geri alınıyor — aşağıda.)
  - (Windows) yönetici yetkisi / UAC, `app.manifest`, Task Scheduler görevi, kayıt defteri
  - (Linux) root betikleri, udev kuralı, DKMS, sysfs izinleri
- [ ] (Linux) Root'un çalıştırdığı/derlediği dosyalar doğrulanmış kopyadan kuruluyor.

<!-- Yetki / izin etkisi: -->

---

## Doğrulama

<!-- Çalıştırdıklarınızı ve sonuçlarını olduğu gibi yazın. -->

- [ ] (Windows) `dotnet build E-Helper.slnx -c Release` geçti
- [ ] (Linux) derleme, `tests/EHelper.Tests`, `test_installation.py`, `test_driver.py` geçti
- [ ] Simülasyonla (`MockHardwareProvider` / `--mock`) denendi
- [ ] CI yeşil (workflow değiştiyse tam farkı okundu)

**Çalıştırmadıklarım / yapılmayanlar:**

<!-- Örn. soğuk açılış testi, farklı model, farklı dağıtım. Boş bırakmayın. -->

---

## Gerçek cihaz kanıtı

<!--
Donanıma, sürücüye, kuruluma ya da izinlere etki eden değişiklikte zorunlu.
Her başlığın altına cevabı yazın. Yapılmadıysa "Yapılmadı", gerekmiyorsa "Uygulanamaz" yazın; boş bırakmayın.
Kullanıcı adı, seri no, MAC adresi gibi bilgileri gizleyin.
-->

#### ▸ Cihaz kimliği
<!-- Üretici, model, BIOS sürümü, işletim sistemi/kernel. Örn. `cat /sys/class/dmi/id/{sys_vendor,product_name,bios_version}` ve `uname -r` çıktısı. -->

#### ▸ Çalıştırılan sürüm
<!--
Hangi commit/derleme test edildi?
(Windows) E-Helper sürümü ve derlenen exe'nin `sha256` değeri (`Get-FileHash`).
(Linux) Modül sürümü ve `sha256sum "$(modinfo -n excalibur)"` çıktısı.
-->

#### ▸ Komut çıktıları
<!--
Değişikliğe ait gerçek çıktılar. Çıktıyı kod bloğu içinde yapıştırın, özetlemeyin.
(Windows) Uygulamanın günlük (log) çıktısı, okunan EC/WMI değerleri, arayüz görüntüsü.
(Linux) Okuma değerleri, `ls -l` ile izinler, `dmesg` satırları.
-->

#### ▸ Geri alma / kaldırma
<!-- Kaldırmanın ya da eski hâle dönüşün çalıştığını gösteren çıktı. -->

#### ▸ Testi yapan kişi
<!-- Siz mi, başka biri mi? Başkasıysa o kişi bu PR'a kısa bir yorum yazarak doğrulayacak. -->

#### ▸ Yapılmayan testler
<!-- Cihaz üzerinde yapılmayan her şeyi yazın: soğuk açılış, farklı model, farklı Windows sürümü ya da Linux dağıtımı vb. -->

---

## Belgeler

- [ ] `README.md` ve `README_en.md` birlikte güncellendi (ya da gerekmiyor)
- [ ] Uygulama metinleri TR/EN birlikte eklendi (ya da gerekmiyor)
- [ ] Doğrulanmamış hiçbir şey "çalışıyor" diye yazılmadı

---

## Sürüm

<!--
Sürüm numarasını, tag'i ve release'i yalnızca maintainer belirler; PR'da `EHelper.csproj` içindeki sürümü değiştirmeyin.
Aşağıda yalnızca bu PR'ın yeni bir sürüm çıkarmayı gerektirip gerektirmediğini belirtin. Karar maintainer'ındır.
-->

- [ ] Sürüm numarası, tag ve release bu PR'da değişmedi

Bu PR için (birini işaretleyin):

- [ ] Yeni sürüm gerekmiyor (dokümantasyon, CI, iç düzenleme ya da bir sonraki sürümle birlikte çıkabilir)
- [ ] Yeni sürüm gerekiyor. Önerilen tür: yama (hata düzeltme) / küçük (yeni özellik) / büyük (uyumsuz değişiklik)

<!-- Yeni sürüm gerekiyorsa gerekçe (kullanıcıya ne değişiyor, neden beklememeli): -->

---

## AI kullanımı

- [ ] AI aracı kullanılmadı
- [ ] AI aracı kullanıldı; araç `AGENTS.md` ve `CONTRIBUTING.md`'yi okudu. Aşağıda neyin elle doğrulandığı yazıldı.

<!-- AI kullanıldıysa: araç/model, ne ürettirildi, ben neyi çalıştırıp doğruladım: -->
