# Gerçek cihaz kanıtı

Soğuk açılış testi yapılmadı olarak kalabilir. Mevcut çalışan sürücünün sürüm
numarası 1.0.1 olsa bile yeni DMI politikası için güncel binary yeniden kurulmalı;
aynı sürümde farklı srcversion varsa `--reload-driver` bunu saptar. GUI normal
kullanıcıyla çalışır. Aşağıdakiler kullanıcı terminalinde açıkça çalıştırılır;
hiçbiri otomatik reboot yapmaz.

## Kurulum ve salt okunur rapor

E-Helper'ı kapatıp depo kökünde:

```bash
bash linux/install.sh --reload-driver
bash linux/scripts/collect-evidence.sh --kernel-log
```

Collector yalnızca okur. `--kernel-log`, sadece `sudo dmesg` okuması için açık
istektir. Rapor kimlik, modinfo, etkin sürüm/srcversion, DKMS durumu, module SHA-256,
fan/pwm1 okumaları ve sayısal dosya sahipliklerini içerir. Seri numarası veya MAC
istenmez. Kullanıcı/host/e-posta/MAC metinleri filtrelenir; paylaşmadan önce yine
kendiniz kontrol edin. Çıktı `linux/out/evidence-*/report.txt` altındadır, Git'e
kendiliğinden eklenmez ve hiçbir yere yüklenmez.

## Fiziksel kayıt

Tarihin göründüğü kısa videoda fiziksel klavyeyi gösterin. Arayüzden renkleri,
parlaklığı ve efektleri değiştirin. Her güç planında terminalden gerçek pwm1 ve
fan değerlerini gösterin; değerler değişmiyorsa değiştirmiş gibi yazmayın:

```bash
date --iso-8601=seconds
for path in /sys/class/hwmon/hwmon*; do
    if [ "$(cat "$path/name" 2>/dev/null)" = excalibur_wmi ]; then
        for attribute in pwm1 fan1_input fan2_input; do
            printf '%s: ' "$attribute"
            cat "$path/$attribute"
        done
    fi
done
```

`pwm1` fan PWM'i değildir: high-power=1, gaming=2, text=3, low-power=4 güç planıdır.
Videoyu PR yorumuna ekleyip bağlantısını paylaşın; gizli pencere/hesap bilgileri
ve masaüstünün gereksiz kısımları görünmesin. Asistan fiziksel klavyenin videosunu
veya sizin yerinize fiziksel sonuç doğrulamasını üretemez.

## Kaldırma ve sonrasındaki izinler

Aşağıdaki işlem gerçekten uygulamayı kaldırır; yalnızca test etmeye hazırken
çalıştırın. Grafik uygulama kapalı olsun:

```bash
set -o pipefail
bash linux/uninstall.sh 2>&1 | tee linux/out/uninstall-local.txt
bash linux/scripts/collect-evidence.sh --after-uninstall
```

Kaldırma çıktısını paylaşmadan önce kullanıcı adı/yerel yol gibi kişisel bilgileri
gizleyin. Collector raporundaki color/mode/brightness ve pwm1 root'a dönmeli,
`raw` root/0200 kalmalıdır. Bu varsayılan kaldırma driver'ı korur. `--remove-driver`
ayrıca denenmediyse açıkça “Yapılmadı” yazılır; yüklü modül zorla kaldırılmaz.
İsterseniz sonra normal kurulum betiğiyle uygulamayı tekrar kurabilirsiniz.
