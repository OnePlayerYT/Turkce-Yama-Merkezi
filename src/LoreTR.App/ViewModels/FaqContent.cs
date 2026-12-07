namespace LoreTR.App.ViewModels;

/// <summary>
/// Sıkça sorulan soruların metinleri. İKİ AYRI LİSTE vardır ve birbirine karıştırılmaz:
///  - <see cref="General"/>: Türkçe Yama Merkezi programı hakkında, hiçbir oyuna özgü bilgi içermez (sol menüdeki sayfa).
///  - Oyun listeleri (<see cref="EldenRing"/>): yalnızca o oyunun sayfasında gösterilir.
/// Cevaplar programın gerçek davranışına göre yazılmıştır; davranış değişirse ilgili cevap da güncellenmelidir.
/// </summary>
public static class FaqContent
{
    private static FaqItem Q(string q, string a) => new() { Question = q, Answer = a };

    // ---------------------------------------------------------------- genel (oyundan bağımsız)
    public static List<FaqGroup> General() =>
    [
        new FaqGroup
        {
            Title = "Başlarken", Icon = "", Items =
            [
                Q("Türkçe Yama Merkezi nedir, ne işe yarar?",
                  "Türkçe Yama Merkezi, oyunlar için hazırlanmış ücretsiz bir Türkçe yama programıdır. Tek bir programda birden çok oyunun Türkçe yamasını kurabilir, " +
                  "ayarlayabilir ve oyunu Türkçe başlatabilirsiniz. Her oyunun kendi sayfası vardır: yamanın durumu, ayarlar ve o oyuna özel sorular orada bulunur."),
                Q("Programı nasıl kullanırım?",
                  "1) Ana Sayfa'dan ya da sol menüdeki Oyunlar listesinden oyununuzu seçin.\n" +
                  "2) Oyunun sayfasındaki büyük düğmeyle yamayı kurun. Kurulum birkaç saniye sürer.\n" +
                  "3) Kurulumdan sonra aynı düğme oyunu Türkçe başlatır.\n\n" +
                  "Oyunun sayfasında isteğe bağlı ayarlar da vardır. Bir ayarı değiştirdiğinizde düğme \"Değişiklikleri Uygula\" olur; ona basmanız yeterlidir. " +
                  "Bir oyunla ilgili ayrıntılı sorular (dil, çevrimiçi oynama, kayıt dosyası gibi) o oyunun sayfasının altındaki sıkça sorulan sorularda cevaplanır."),
                Q("Hangi oyunlar destekleniyor?",
                  "Desteklenen oyunlar Ana Sayfa'da afişleriyle listelenir. Yeni oyunlar eklendikçe aynı listede görünür; listede olmayan bir oyun için henüz yama yoktur."),
                Q("Oyunumu bulamıyor, ne yapmalıyım?",
                  "Türkçe Yama Merkezi, oyunları Steam kütüphanenizden otomatik bulur. Bulamazsa oyunun sayfasındaki durum kartında \"Klasörü değiştir\" bağlantısıyla oyunun klasörünü kendiniz gösterebilirsiniz. " +
                  "Oyunun gerekli dosyaları o klasörde varsa program çalışır; Steam kaydı şart değildir."),
            ]
        },
        new FaqGroup
        {
            Title = "Güvenlik ve oyun dosyaları", Icon = "", Items =
            [
                Q("Oyunumun dosyalarını değiştiriyor mu?",
                  "Hayır. Türkçe Yama Merkezi oyunun orijinal dosyalarını değiştirmez ya da üzerine yazmaz. Türkçe dosyaları sizin bilgisayarınızdaki oyundan üretir ve ayrı bir klasöre koyar; " +
                  "oyuna bu dosyalar ayrı bir yoldan yüklenir. Yamayı kaldırdığınızda oyununuz zaten hiç değişmemiş olur."),
                Q("Kayıt dosyalarıma ne olur?",
                  "Türkçe Yama Merkezi kayıt dosyalarınızı değiştirmez, kopyalamaz ve yedek almaz; kayıtları yalnızca oyunun kendisi yazar. Yamanın kayda etkisi " +
                  "ve oyunlar arası farklar için o oyunun sayfasındaki sıkça sorulan sorulara bakın. Çok değerli bir ilerlemeniz varsa kayıt klasörünüzü kendiniz de kopyalayabilirsiniz."),
                Q("Türkçe Yama Merkezi ücretsiz mi? Resmî bir yazılım mı?",
                  "Tamamen ücretsizdir ve açık kaynaklıdır. Resmî değildir: oyunlar ve markalar ilgili şirketlere aittir ve Türkçe Yama Merkezi onlarla bağlantılı değildir. " +
                  "Oyunların hiçbir dosyası, görseli ya da yazı tipi program içinde dağıtılmaz; her şey sizin bilgisayarınızdaki oyundan üretilir."),
                Q("Kişisel verilerim ya da dosyalarım bir yere gönderiliyor mu?",
                  "Hayır. Türkçe Yama Merkezi kişisel verilerinizi ve dosyalarınızı hiçbir yere göndermez. Program çalışmak için internet bağlantısı da kullanmaz; çeviri dosyaları programla birlikte gelir."),
                Q("Windows ya da antivirüs uyarı verirse?",
                  "Program henüz kod imzası olmayan bir uygulama olabilir; Windows \"bilinmeyen yayıncı\" uyarısı gösterebilir. Programı yalnızca yayıncının paylaştığı yerden indirdiyseniz " +
                  "\"Ek bilgi → Yine de çalıştır\" diyebilirsiniz."),
            ]
        },
        new FaqGroup
        {
            Title = "Çeviri ve güncellemeler", Icon = "", Items =
            [
                Q("Çeviriler nasıl hazırlandı? Ne kadar güvenebilirim?",
                  "Çeviriler yapay zekâ ile hazırlanır ve ikinci bir yapay zekâ ile denetlenir; tamamı insan gözünden geçmiş değildir. Bu yüzden arada garip ya da hatalı cümleler olabilir. " +
                  "Çeviriler zamanla iyileştirilir; düzeltmeler programın yeni sürümleriyle gelir. Yeni sürümü One Player YouTube kanalından ve programı indirdiğiniz sayfadan takip edebilirsiniz."),
                Q("Bir çeviri hatalı ya da garip görünüyor.",
                  "Hatalı gördüğünüz metni One Player YouTube kanalındaki videoların altına yorum olarak yazabilirsiniz. Düzeltmeler yeni sürümlerle gelir."),
                Q("Oyun güncellenirse ne olur?",
                  "Türkçe Yama Merkezi oyunun güncellendiğini fark eder ve yamayı yeniler. Güncellemeyle gelen yeni ya da değişen metinler, çevirisi hazırlanana kadar orijinal dilinde kalır; " +
                  "geri kalan her şey Türkçe görünmeye devam eder. Oyunun yapısı çok değişirse Türkçe Yama Merkezi bunu açıkça söyler ve oyununuza zarar vermez. " +
                  "Oyuna özel ayrıntılar için o oyunun sayfasındaki sorulara bakın."),
            ]
        },
        new FaqGroup
        {
            Title = "Genel", Icon = "", Items =
            [
                Q("Yamayı nasıl kaldırırım?",
                  "Oyunun sayfasında afişin altındaki \"Yamayı kaldır\" bağlantısını kullanın. Türkçe Yama Merkezi'nin oluşturduğu dosyalar ve kısayol silinir. " +
                  "Oyun dosyalarınız zaten hiç değişmediği için kaldırmak oyuna zarar vermez."),
                Q("Hangi platformlarda çalışır?",
                  "Şimdilik yalnızca Windows'ta ve oyunun gerekli dosyalarını içeren kurulumlarla çalışır. Steam kaydı olmayan kurulumlarda klasörü kendiniz göstermeniz gerekir."),
                Q("Yeni bir oyun eklenmesini nasıl isterim?",
                  "Önerilerinizi yayıncıya iletin (videonun altına yorum yazabilirsiniz). Yeni oyunlar hazır oldukça Ana Sayfa'da afişleriyle görünür."),
            ]
        },
    ];

    // ---------------------------------------------------------------- Elden Ring (yalnızca oyunun kendi sayfasında)
    public static List<FaqGroup> EldenRing() =>
    [
        new FaqGroup
        {
            Title = "Kurulum ve oynama", Icon = "", Items =
            [
                Q("Oyunu Türkçe nasıl açarım?",
                  "Bu sayfadaki \"Türkçe Oyna\" düğmesiyle ya da kurulumda masaüstüne eklenen \"Elden Ring Türkçe (Yama Merkezi)\" kısayoluyla. " +
                  "Oyunu Steam'den normal şekilde açarsanız orijinal oyun açılır: İngilizce ve çevrimiçi. Bu, yama kuruluyken de değişmez."),
                Q("Çevrimiçi oynayabilir miyim?",
                  "Türkçe yamayla hayır. Türkçe oyun, Easy Anti-Cheat olmadan ve çevrimdışı çalışan bir yükleyiciyle (me3) açılır; çağrı, istila, birlikte oynama gibi " +
                  "çevrimiçi özellikler bu modda kullanılamaz. Çevrimiçi oynamak isterseniz oyunu Steam'den normal açmanız gerekir; o zaman oyun Türkçe değil, İngilizce açılır. " +
                  "Yani aynı anda hem Türkçe hem çevrimiçi oynamak mümkün değildir."),
                Q("Önce yamasız oynadım, ilerledim. Yamayı kurunca aynı kayıttan devam eder miyim?",
                  "Evet. Türkçe oyun da oyunun kendi kayıt dosyasını (ER0000.sl2) kullanır; ayrı bir kayıt açılmaz, kayıt kopyalanmaz ve değiştirilmez. " +
                  "Yamasız oynadığınız ilerleme, yamayı kurduktan sonra \"Devam Et\" ile aynen karşınıza gelir."),
                Q("Türkçe oynadım, sonra yamayı kaldırdım (ya da Steam'den açtım). İlerlemem duruyor mu?",
                  "Evet. Kayıt dosyası aynı olduğu için Türkçe modda ulaştığınız yerden, yamayı kaldırdıktan sonra ya da oyunu Steam'den normal açarak devam edebilirsiniz. " +
                  "Oyun kayıtta eşya ve olay kimliklerini tutar, Türkçe metinleri değil; bu yüzden yamanın kayıtta bıraktığı bir iz yoktur.\n\n" +
                  "İki durumda dikkat edin: (1) Steam Bulut açıksa Steam, farklı bilgisayarlardaki kayıtlar çakışırsa hangisini alacağınızı sorabilir; son oynadığınızı seçin. " +
                  "(2) Türkçe Yama Merkezi yedek almaz. Çok değerli bir ilerlemeniz varsa %AppData%\\EldenRing klasörünü kendiniz de kopyalayın."),
                Q("Hesabım banlanır mı?",
                  "Türkçe modda oyun çevrimdışıdır ve hesabınız çevrimiçi sistemlere bağlanmaz. Yama yalnızca metin ve yazı tipi dosyalarını değiştirir; oyunun kodunu ya da kaydını değiştirmez. " +
                  "Bu şekilde oynayanlara yaptırım uygulandığına dair bilinen bir örnek bulamadık; yine de Türkçe Yama Merkezi resmî bir yazılım değildir ve garanti veremeyiz. " +
                  "En güvenlisi çevrimiçi oynarken oyunu Steam'den açmaktır."),
                Q("Elden Ring güncellenirse ne olur?",
                  "Masaüstü kısayolundan açtığınızda yama gerekirse kendini yeniler ve oyun öyle başlar; ayrıca bir şey yapmanız gerekmez. " +
                  "Güncellemeyle gelen yeni ya da değişen metinler çevirisi hazırlanana kadar İngilizce kalır."),
            ]
        },
        new FaqGroup
        {
            Title = "Ayarlar", Icon = "", Items =
            [
                Q("Oyunun dili Steam'de neden English olmalı?",
                  "Yama, oyunun İngilizce metin dosyalarının yerine Türkçesini koyar. Elden Ring'in Türkçe dil seçeneği olmadığı için Türkçe, İngilizce yuvasına yerleştirilir. " +
                  "Oyunun dili Steam'de başka bir dile (Fransızca, Almanca gibi) ayarlıysa oyun o dilin dosyalarını okur ve yama görünmez.\n\n" +
                  "Ayar: Steam → Kütüphane → ELDEN RING → sağ tık → Özellikler → Dil → English."),
                Q("\"Eşya ve silah adları\": Türkçe ve Orijinal arasındaki fark nedir?",
                  "Türkçe seçiliyse eşya, silah, zırh ve yetenek adları ile bölge ve karakter unvanları da çevrilir (ör. \"Sazlık Diyarı Zırhı\"). Orijinal seçiliyse bu adlar İngilizce kalır, " +
                  "açıklamalar yine Türkçe olur. Wiki ve rehberlerle birlikte oynayanlar genellikle Orijinal'i tercih eder, çünkü eşyayı İngilizce adıyla arayabilirler."),
                Q("Neden bazı adlar (Radagon, Melina, Limgrave, Erdtree) İngilizce?",
                  "Türkçe karşılığı olmayan kişi ve uydurma yer adları bilerek olduğu gibi bırakıldı; bunlar cümle içinde Türkçe ek alır (\"Radagon'un\", \"Erdtree'nin\"). " +
                  "Anlamı olan yer adları, unvanlar ve lakaplar Türkçe seçiliyken çevrilir (\"Yuvarlak Masa Sığınağı\", \"Kara Şövalye\")."),
                Q("Shadow of the Erdtree için ayrı bir ayar var mı?",
                  "Hayır. Shadow of the Erdtree oyununuzda kuruluysa metinleri ana oyunla birlikte otomatik gelir ve yukarıdaki Türkçe / Orijinal seçimini aynen izler. " +
                  "DLC'si olmayan oyuncularda DLC metinleri zaten kullanılmaz."),
                Q("Tarnished Pack Türkçe mi?",
                  "Evet. Tarnished Pack'in yeni silahları, zırhları, Hayalet At görünümleri ve ilgili menü metinleri oyunun ana metin tablolarına eklenmiştir; bu yüzden ana oyunun çevirisiyle birlikte Türkçe gelir. " +
                  "Ayrı bir anahtarı yoktur. Kullanım koşulları gibi hukuki metinler bilerek orijinal bırakıldı."),
                Q("Yazı tipini nasıl değiştiririm?",
                  "Sayfadaki Yazı tipi listesinden seçin. Liste, bilgisayarınızda kurulu ve Türkçe harflerin hepsini içeren yazı tiplerini gösterir; her biri kendi görünüşüyle yazılır. " +
                  "Yanındaki klasör düğmesiyle kendi .ttf, .otf ya da .ttc dosyanızı da seçebilirsiniz. Önizleme, oyunda göreceğiniz harf şekillerini gösterir. " +
                  "Seçimden sonra \"Değişiklikleri Uygula\"ya basın.\n\n" +
                  "Yazı boyutu %80 ile %120 arasında ayarlanır. Metin kutulardan taşıyorsa boyutu küçültün; çok geniş yazı tipleri otomatik biraz küçültülür."),
                Q("Harfler (ş, ı, ğ) kare ya da bozuk görünüyor, ne yapmalıyım?",
                  "Oyunun kendi fontunda bu harfler Türkçe Yama Merkezi tarafından eklenir ve doğru görünmelidir. Seçtiğiniz yazı tipinde bir harf bozuk görünüyorsa listeden \"Oyunun kendi fontu\"nu seçip " +
                  "\"Değişiklikleri Uygula\"ya basın. El yazısı gibi süslü yazı tiplerinin oyunda okunması zor olabilir."),
            ]
        },
        new FaqGroup
        {
            Title = "Sorun giderme", Icon = "", Items =
            [
                Q("Oyun açıldı ama Türkçe değil, İngilizce görünüyor.",
                  "Sırayla kontrol edin:\n" +
                  "1) Oyunu bu sayfadaki \"Türkçe Oyna\" ile ya da masaüstü kısayolundan mı açtınız? Steam'den açılan oyun her zaman orijinaldir.\n" +
                  "2) Düğme \"Değişiklikleri Uygula\" gösteriyorsa önce ona basın.\n" +
                  "3) Oyunun dili Steam'de English mi?\n" +
                  "4) Hâlâ olmuyorsa yamayı kaldırıp yeniden kurun."),
                Q("Hangi metinler Türkçe değil?",
                  "Türkçe karşılığı olmayan kişi ve uydurma yer adları (Radagon, Limgrave gibi) bilerek olduğu gibi bırakıldı. Ayrıca oyuncuların yere bıraktığı turuncu mesajların kalıp cümleleri ile kullanım koşulları şimdilik çevrilmedi. " +
                  "Bunların dışında menüler, konuşmalar, eşya, silah ve zırh açıklamaları, öğreticiler ve sistem mesajları Türkçedir."),
                Q("Başka modlarla birlikte kullanabilir miyim?",
                  "Türkçe Yama Merkezi kendi ayrı yükleme ayarıyla çalışır ve diğer modlarınızın dosyalarına dokunmaz. Ancak aynı metin dosyalarını (item ve menu mesajları) değiştiren bir mod " +
                  "varsa ikisi birlikte çalışmaz; hangisi oyuna yüklenirse onun metinleri görünür. Diğer modlarınızı kendi yükleyicinizle açmanız önerilir."),
            ]
        },
    ];
}
