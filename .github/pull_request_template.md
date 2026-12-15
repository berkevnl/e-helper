<!--
Bu şablonu eksiksiz doldurun. Uygulanmayan maddeyi silmeyin, "Uygulanamaz" yazın.
Ayrıntılar: CONTRIBUTING.md. AI aracı kullandıysanız AGENTS.md'yi okuttuğunuzdan emin olun.
Yalnızca belge PR'larında Özet, Alan, Değişiklikler ve Belgeler bölümlerini doldurmanız yeterli; diğerlerine "Uygulanamaz" yazın.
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

- [ ] Telemetri, ağ çağrısı ya da otomatik veri gönderimi eklemedim.
- [ ] Yeni NuGet paketi eklemedim. (Eklediysem: gerekçe, boyut, lisans, ağ erişimi, güvenlik denetimi sonucu aşağıda.)
- [ ] Derleme sırasında veri gönderen bağımlılıklar için opt-out ayarlı (örn. `AVALONIA_TELEMETRY_OPTOUT=1`).
- [ ] `NuGetAudit` kapalı değil, uyarı bastırılmadı.

<!-- Bağımlılık detayı: -->

---

## Donanım ve izinler

- [ ] Yeni WMI/EC komutu, değer aralığı ya da ham erişim eklemedim.
- [ ] Yazılan değerler sınırlandırılıp doğrulanıyor; mümkünse yazma sonrası geri okunuyor.
- [ ] Root ile çalışan kod, udev, DKMS ya da izin kapsamı değişmedi. (Değiştiyse: hangi dosya, hangi kullanıcı, nasıl geri alınıyor — aşağıda.)
- [ ] Root'un çalıştırdığı/derlediği dosyalar doğrulanmış kopyadan kuruluyor.

<!-- İzin / root etkisi: -->

---

## Doğrulama

<!-- Çalıştırdıklarınızı ve sonuçlarını olduğu gibi yazın. -->

- [ ] Windows: `dotnet build E-Helper.slnx -c Release` geçti
- [ ] Linux: derleme, `tests/EHelper.Tests`, `test_installation.py`, `test_driver.py` geçti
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
<!-- Hangi commit/derleme test edildi? Linux'ta modül sürümü ve `sha256sum "$(modinfo -n excalibur)"` çıktısı. -->

#### ▸ Komut çıktıları
<!-- Değişikliğe ait gerçek çıktılar: okuma değerleri, `ls -l` ile izinler, `dmesg` satırları. Çıktıyı kod bloğu içinde yapıştırın, özetlemeyin. -->

#### ▸ Çalışırken kayıt
<!-- Zaman damgalı kısa ekran kaydı ya da fotoğraf (ışık, güç planı, fan devri değişimi). Bağlantı ya da dosya ekleyin. -->

#### ▸ Geri alma / kaldırma
<!-- Kaldırmanın ya da eski hâle dönüşün çalıştığını gösteren çıktı. -->

#### ▸ Testi yapan kişi
<!-- Siz mi, başka biri mi? Başkasıysa o kişi bu PR'a kısa bir yorum yazarak doğrulayacak. -->

#### ▸ Yapılmayan testler
<!-- Cihaz üzerinde yapılmayan her şeyi yazın: soğuk açılış, farklı model, farklı dağıtım vb. -->

---

## Belgeler

- [ ] `README.md` ve `README_en.md` birlikte güncellendi (ya da gerekmiyor)
- [ ] Uygulama metinleri TR/EN birlikte eklendi (ya da gerekmiyor)
- [ ] Doğrulanmamış hiçbir şey "çalışıyor" diye yazılmadı

---

## Sürüm

- [ ] Sürüm numarası, tag ve release değişmedi (bunlar maintainer'a aittir)

---

## AI kullanımı

- [ ] AI aracı kullanılmadı
- [ ] AI aracı kullanıldı; araç `AGENTS.md` ve `CONTRIBUTING.md`'yi okudu. Aşağıda neyin elle doğrulandığı yazıldı.

<!-- AI kullanıldıysa: araç/model, ne ürettirildi, ben neyi çalıştırıp doğruladım: -->
