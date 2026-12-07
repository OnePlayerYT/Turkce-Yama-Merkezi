# Türkçe Yama Merkezi

Elden Ring ve **Shadow of the Erdtree** için ücretsiz, açık kaynaklı Türkçe yama. Program Windows 10/11 (64 bit) üzerinde çalışır. .NET çalışma zamanı Windows paketine dahildir.

## İndirme ve kurulum

1. [Releases](https://github.com/OnePlayerYT/Turkce-Yama-Merkezi/releases) bölümünde **Assets** listesinden Windows ZIP'ini indir.
2. ZIP'in tamamını bir klasöre çıkar. TurkceYamaMerkezi.exe dosyasına çift tıkla. Dosyalar klasörünü EXE'nin yanında tut.
3. Steam'de Elden Ring dilini **English** seç. Program oyunu bulamazsa Klasörü değiştir seçeneğiyle oyunun Game klasörünü göster.
4. İsim tercihini seç ve **Türkçe Yamayı Kur** düğmesine bas. Kurulum tamamlanınca **Türkçe Oyna** ile başlat.

Türkçe oyun oturumu, me3 ile çevrimdışı açılır. Çevrimiçi oynamak için Elden Ring'i Steam'den normal şekilde başlat. Yama dosyaları ayrı bir klasöre yazılır. Kaldırmak için programdaki **Yamayı kaldır** bağlantısını kullanabilirsin.

## Çeviri durumu

0.9.11 bir taslak sürümdür. Türkçe metinler yapay zekâ yardımıyla hazırlandı. Bir hata gördüysen metni ve oyunda nerede geçtiğini belirt. [One Player](https://www.youtube.com/@OnePlayerT)

## Windows uygulamasını kaynak kodundan derleme

Windows x64, .NET SDK 10.0.401 ve NuGet erişimiyle depo kökünden çalıştır:

```powershell
dotnet publish src/LoreTR.App/LoreTR.App.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.12 -p:DebugType=none -p:DebugSymbols=false -o out/publish
```

Uygulama out/publish klasörüne çıkar. Oyuncu paketindeki çeviri verileri ve me3 bu komutun derleme çıktısı değildir. Windows yayın ZIP'inde bunlar Dosyalar/packs ve Dosyalar/tools/me3 altında sağlanır. Yayın ZIP'inin kökündeki EXE, standart .NET uygulama barındırıcısıdır ve Dosyalar/TurkceYamaMerkezi.dll dosyasını yükler.

Testleri çalıştırmak için:

```powershell
dotnet run --project tests/LoreTR.Tests
```

## Kaynak ve lisans

- Program kodu [GPL-3.0-or-later](LICENSE) lisanslıdır.
- Çeviri metinleri CC BY-NC-SA 4.0 lisanslıdır.
- Çevrimdışı mod yükleyicisi [me3](https://github.com/garyttierney/me3) ve [SoulsFormatsNEXT kaynakları](external/SoulsFormatsNEXT) kendi lisanslarıyla dağıtılır.

Elden Ring ve Shadow of the Erdtree, FromSoftware ve Bandai Namco'nun ticari markalarıdır. Türkçe Yama Merkezi bağımsız bir topluluk projesidir.
