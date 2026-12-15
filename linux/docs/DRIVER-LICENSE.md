# Excalibur sürücüsü: kaynak ve çözülmemiş lisans farklılığı

Kontrol tarihi: 15 Aralık 2026. Bu belge yeni bir lisans bildirimi değildir.

## Doğrulanan kaynaklar

Sürücü [thekayrasari/excalibur](https://github.com/thekayrasari/excalibur)
projesinden, `ec785aecc0c191c03e580b369542209517a432e2` revizyonundan alınmıştır.

- Bu revizyondaki [LICENSE](https://github.com/thekayrasari/excalibur/blob/ec785aecc0c191c03e580b369542209517a432e2/LICENSE)
  MIT metnini ve `Copyright (c) 2025 Kayra Sarı` bildirimini içerir.
- Aynı revizyondaki [excalibur.c](https://github.com/thekayrasari/excalibur/blob/ec785aecc0c191c03e580b369542209517a432e2/excalibur.c)
  `SPDX-License-Identifier: GPL-2.0-or-later`, 2024 Kayra Sari telif bildirimi ve
  `MODULE_LICENSE("GPL v2")` deklarasyonunu içerir.
- İnceleme sırasında upstream ana dalındaki LICENSE ve C dosyasında da bu
  farklılık sürmektedir. LICENSE geçmişindeki
  [`71e26ce5680d0af156b9a8a9eb86c54b465a709d`](https://github.com/thekayrasari/excalibur/commit/71e26ce5680d0af156b9a8a9eb86c54b465a709d)
  commit mesajı GPL-3.0 dese de dosyanın gerçek içeriği MIT'dir. Commit mesajı,
  kaynak dosyasının lisans deklarasyonunun yerine kabul edilmemiştir.

## Bu portta yapılanlar

Özgün MIT LICENSE dosyası, C dosyasının SPDX satırı, telif bildirimi ve
MODULE_LICENSE satırı değiştirilmeden korunmuştur. E-Helper'ın GPL-3.0 lisansı
üçüncü taraf sürücüye yeni bir lisans olarak uygulanmamıştır. Sürücü, uygulamadan
ayrı DKMS bileşenidir. Kilitleme/CP231 düzeltmeleri ve yerel sürüm numarası
[sürücü notlarında](../drivers/excalibur/README.e-helper.md) ayrıca açıklanır.

Arch paketinin `LicenseRef-Excalibur-Upstream-Ambiguity` girdisi bu çözümlenmemiş
metadata durumuna işaret eder; yeni bir lisans vermez veya MIT/GPL arasında
sessizce seçim yapmaz. Paket bu belgeyi ve özgün sürücü LICENSE dosyasını taşır.

## Özgün geliştiriciden açıklama gerekenler

1. MIT LICENSE bütün sürücüyü mü, yalnızca başka bileşenleri mi kapsıyor?
2. C dosyası için GPL-2.0-or-later tek lisans mı, yoksa MIT ile açıkça alternatif
   bir lisanslama mı amaçlandı?
3. GPL-3.0 ifadesi geçen commit mesajlarıyla dosya içerikleri arasındaki farkın
   amaçlanan düzeltmesi nedir?

Bu sorular geliştiricinin açık beyanı veya upstream düzeltmesiyle çözülmelidir.
Burada bir açıklama alındığı, yeniden lisanslama yapıldığı veya dağıtımın hukuki
olarak onaylandığı iddia edilmez. Özgün geliştiriciden açıklama istemek için [issue #20](https://github.com/thekayrasari/excalibur/issues/20) açılmıştır. Yanıt beklenmektedir; yayın öncesi bu belirsizlik değerlendirilmelidir.
