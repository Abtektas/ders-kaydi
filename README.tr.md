# Lectsave

[English](README.md) | **Türkçe**

Öğretmenler için küçük bir ekran kayıt programı. Windows 10/11'de ve Apple işlemcili Mac'lerde (macOS 14 veya üstü) çalışır. Arayüzü Türkçe ve İngilizcedir: bilgisayarın diliyle açılır, pencerenin altındaki düğmeyle değişir.

- Bir ekranı 1920x1080, 60 fps MP4 olarak kaydeder. Mikrofonu, bilgisayarın sesini veya ikisini birden alır.
- Bilgisayarın donanımı destekliyorsa H.265, desteklemiyorsa H.264 kullanır.
- Fareyi izleyen bir lazer işaretçi gösterir. Düğmeyle, Windows'ta F9, Mac'te Control-Option-L ile açılıp kapanır.
- Kayıt bitince videoya ad verebilirsiniz.
- Videoyu H.265 (daha küçük) ve H.264 (her yerde açılır) arasında dönüştürür. Asıl video değişmez.
- Yarıda kesilen dersi korur ve program yeniden açılınca onarır.

Kurulum ve yönetici izni gerekmez, program interneti yalnızca kendi güncellemeleri için kullanır. Videolar bilgisayarınızda kalır: Windows'ta `Videolar`, Mac'te `Filmler` içindeki `Ders Kayıtları` klasöründe.

İlk kez mi kullanıyorsunuz? Önce [İndirme](#i̇ndirme), sonra [İlk kaydınız](#i̇lk-kaydınız) bölümünü okuyun.

## İndirme

[sürümler](https://github.com/Abtektas/lectsave/releases) sayfasından Windows için `Lectsave.exe`, Mac için `Lectsave-mac.zip` dosyasını indirin.

Programların ücretli bir imza sertifikası yok, bu yüzden ilk açılışta bir adım daha gerekir:

- **Windows:** Windows'un SmartScreen uyarısı çıkarsa "Ek bilgi"ye, sonra "Yine de çalıştır"a basın.
- **Mac:** Zip dosyasını açın, uygulamayı Uygulamalar klasörüne taşıyın ve bir kez açın. macOS engelleyince Sistem Ayarları > Gizlilik ve Güvenlik bölümünde "Yine de Aç"a basın. Uygulama mikrofon ve ekran kaydı izni ister. Ekran kaydına izin verdikten sonra uygulamayı kapatıp yeniden açın.

## İlk kaydınız

Bu bir deneme sürümüdür. İlk gerçek dersten önce 5 dakikalık bir deneme kaydı yapın.

1. Programı açın. "Mikrofon" açık kalsın. Derste video veya ses varsa "Bilgisayarın sesi" de açık kalsın.
2. Kırmızı "Kaydı başlat" düğmesine basın. Pencere kaybolur, ekranın köşesinde küçük bir şerit çıkar.
3. Konuşun ve şeritteki mikrofon çubuğunun hareket ettiğine bakın. Küçük yazılı bir belge açın, "Lazer" düğmesini deneyin.
4. "Kaydı bitir"e basın. Videoya bir ad yazıp "Kaydet"e basın.
5. "Videoyu izle"ye basın. Yazılar net mi, sesiniz anlaşılıyor mu, ses ile görüntü uyuyor mu, kontrol edin.

"Kayıtlarım" düğmesi bütün videoların olduğu klasörü açar.

### Henüz denenmeyenler

Otomatik testler GitHub'ın sanal bilgisayarlarında çalışıyor. Orada şunlar denenmedi:

- gerçek bir mikrofon
- yaklaşık bir dakikadan uzun ders
- Windows'ta ekran kartıyla kayıt ve kayıt sırasında H.265
- MacBook'un kendi ekranı ve Mac'te ilk açılıştaki izin adımları
- birden fazla ekran
- macOS 14 (macOS 15 ve 26 test edildi)

## Hangi durumda ne yapmalı?

| Durum | Yapılacak |
| --- | --- |
| Slayt veya belge anlatmak | Mikrofonu açın, isterseniz lazer işaretçiyi de açın. Küçük şerit videoda görünmez. |
| Derste video veya ses oynatmak | "Bilgisayarın sesi"ni de açın. Kulaklık takın, yoksa mikrofon hoparlörün sesini ikinci kez kaydeder. |
| Ara vermek | "Duraklat"a, dönünce "Devam et"e basın. Ara videoda yer almaz. |
| Birden fazla ekran | Başlamadan önce ekranı seçin. Yalnızca o ekran kaydedilir. |
| Çevrim içi ders kaydetmek | Önce katılımcılardan izin alın. Onların sesi de bilgisayarın sesiyle kaydedilir. |
| Öğrenciler videoyu açamıyor | Video büyük olasılıkla H.265'tir. "Video dönüştür" ile H.264 kopyası hazırlayın. Daha büyüktür ama neredeyse her yerde açılır. |
| Ders sırasında bilgisayar veya program kapandı | Programı yeniden açın. Kaydı onarır, ama son saniyeler eksik olabilir. |

Bilmekte yarar var:

- Seçilen ekrandaki her şey kaydedilir, bildirimler ve özel mesajlar da. Rahatsız Etmeyin modunu açın, öğrencilerin görmemesi gerekenleri kapatın.
- Mikrofondan birkaç saniye ses gelmezse şeritte uyarı çıkar. Devam etmeden mikrofonu kontrol edin.
- MacBook ekranı 16:9'dan daha yüksektir. Ekranın tamamı kaydedilir, videonun yanlarında ince siyah boşluk kalır. Küçük yazılar zor okunuyorsa kayıttan önce Sistem Ayarları > Ekranlar bölümünde "Daha Büyük Metin"i seçin.

## Güncelleme

Lectsave açılınca GitHub'da daha yeni bir sürüm olup olmadığına bakar. Varsa pencerenin altında "Şimdi güncelle" düğmesi çıkar. Bir kez basmanız yeter: yeni sürüm iner, eskisinin yerine geçer ve Lectsave yeniden açılır. Videolarınız ve ayarlarınız olduğu gibi kalır. İnternet yoksa programın geri kalanı her zamanki gibi çalışır.

- Lectsave sizinle veya videolarınızla ilgili hiçbir bilgi göndermez. GitHub, her indirmede olduğu gibi IP adresinizi görür.
- Siz düğmeye basmadan yeni sürüm indirilmez, kayıt sırasında da güncelleme başlamaz.
- Lectsave yalnızca yapımcısının imzasını taşıyan daha yeni sürümleri kurar. İmza anahtarı GitHub'da durmaz, bu yüzden GitHub hesabını ele geçiren biri size sahte bir güncelleme gönderemez.
- 1.3 ve daha eski sürümlerde bu düğme yoktur. En yeni sürümü bir kez elle indirin. Mac'te macOS o zaman izinleri yeniden sorar. Sonraki güncellemeler aynı uygulama olarak imzalandığı için izinlerin kalması gerekir.

## "Ders Kaydı" sürümünden geçiş

Program 1.2 sürümüne kadar Ders Kaydı adını taşıyordu. Lectsave mevcut `Ders Kayıtları` klasörünü kullanmaya devam eder, eski videolarınız yerinde kalır. Eski sürümde yarım kalan kayıtları da onarır. Eski programı silebilirsiniz. Mac'te Lectsave izinleri bir kez daha ister.

Programı derleme bilgisi [İngilizce sayfada](README.md#build), içindeki diğer yazılımların lisansları [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) dosyasındadır.
