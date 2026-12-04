# Orderflow

Depoda 10 ürün var. Kendi sitenden 7, pazaryerinden 6 adetlik iki sipariş aynı anda geliyor. Orderflow, hangi siparişe stok ayrıldığını, hangisinin neden beklediğini ve operatörün sonraki adımını gösteren Türkçe bir sipariş operasyon paneli.

Sipariş ve stok akışı doğrudan çalışır. İsteğe bağlı depo simülatörü, gönderim kayda geçtiği hâlde ilk yanıtın kaybolduğu durumu gösterir. Her iki akış sentetik verilerle çalışır.

## Mac’te açılış

.NET 11 SDK, Angular 22 ile uyumlu Node.js ve PostgreSQL 18 yeterli. Node 24 kullanıyorsanız en az 24.15 gerekir. Docker veya gerçek pazaryeri hesabı gerekmez.

```sh
brew services start postgresql@18
cp -n .env.example .env
./scripts/setup-local-db.sh
./scripts/dev-local.sh
```

Veritabanı kurulumunu PostgreSQL’de rol ve veritabanı oluşturabilen yerel hesapla çalıştırın. Gerekirse komutun başında `PGUSER` ile bu hesabı belirtin. Kurulum `fulfillment_desk` ve `fulfillment_warehouse` veritabanlarını oluşturur. API ilk açılışta migration’ları uygular. Demo operatör bilgileri `.env.example` dosyasındadır.

[Panel](http://127.0.0.1:4200) · [API sağlık kontrolü](http://127.0.0.1:5271/api/health) · [OpenAPI sözleşmesi](http://127.0.0.1:5271/openapi/v1.json)

## Demo 1 · Aynı stoğa iki sipariş

Uygulama açıkken ayrı bir terminalden `node scripts/demo.mjs stock` çalıştırın. Betik iki siparişi aynı anda gönderir ve bekleyen siparişin bir kopyasını tekrar yollar. Senaryo UCL-10 ürününde 10 fiziksel ve 0 ayrılmış stokla başlar.

1. **Siparişler** ekranında bir kaydın **Stok ayrıldı**, diğerinin **Stok bekliyor** olduğunu görün. Önce hangi siparişin tamamlanacağı sabit değildir. Bekleyen siparişte eksik miktar 3’tür.
2. Stok ayrılan siparişi açın ve gerekçeli olarak iptal edin. **Stok** ekranında fiziksel stok hâlâ 10, ayrılmış miktar 0 olur.
3. Bekleyen siparişte **Tekrar değerlendir**, sonra **Sevki onayla** düğmesine basın. 6 adetlik sipariş sevk edildiyse fiziksel miktar 4, 7 adetlik sipariş sevk edildiyse 3 olur. Ayrılmış stok her iki durumda da sıfırdır.
4. Stok ekranında **Matkap ucu seti** satırını açıp rezervasyon, bırakma ve sevk hareketlerini okuyun.

Panel adımlarının tamamını terminalden yürütmek için `node scripts/demo.mjs stock --auto` kullanın. Senaryo stok verisini değiştirir. Aynı başlangıçtan yeniden denemek için temiz bir demo veritabanı hazırlayın.

## Demo 2 · Depo kaydetti, yanıt kayboldu

İlk çalıştırmayı `Ctrl+C` ile kapatıp `./scripts/dev-local.sh --warehouse` çalıştırın. Sonra ikinci terminalde `node scripts/demo.mjs warehouse` komutuyla demo siparişini oluşturun.

Panelden siparişi açıp **Depoya gönder** düğmesine basın. Simülatör gönderimi kendi veritabanına kaydeder ve ilk yanıtı geciktirir. Ardından panelde **Yanıt zaman aşımına uğradı**, sonra **Depoda doğrulandı** görünür. Gönderim kimliği aynı kalır ve stok hareketlerinde tek sevk kaydı bulunur. Otomatik akış için `node scripts/demo.mjs warehouse --auto` kullanabilirsiniz.

Depo erişilemez kalırsa kayıt **İnceleme gerekli** olur ve stok ayrılmış durumda kalır. Depo döndüğünde aynı referansla yeniden deneyebilirsiniz. Simülatörün sözleşmesi tekrar gelen aynı referans ve içeriğe önceki sevk onayını döndürür.

## Bir siparişin sistemde izlediği yol

- Web ve pazaryeri farklı JSON biçimleri kullanır. API ikisini ortak modele çevirir. Aynı kanal, sipariş numarası ve içerik mevcut kaydı döndürür. Aynı numarayla farklı içerik gelirse API `409` verir. Örnekler [samples](samples) dizininde.
- Siparişin ürün satırları tek PostgreSQL transaction’ında kilitlenir. Tüm ürünler yeterliyse rezervasyon yapılır. Eksik ürün varsa tamamı bekler. İptal ile sevk aynı sipariş kilidinden geçer.
- Depo gönderiminde sipariş ve iş kaydı birlikte commit edilir. Arka plan işleyicisi PostgreSQL’den süreli bir iş hakkı alır. Ağ çağrısı transaction dışında yürür. Süresi dolan iş tekrar alınabilir. Depo onayından sonra sipariş ve stok aynı transaction’da tamamlanır.
- Angular 22’de **Signal Forms** form hatalarını, **Angular Aria** stok formundaki klavyeyle ürün seçicisini yönetir. Backend ASP.NET Core 11, EF Core ve PostgreSQL kullanır.

## Doğrulama

| Kontrol | Komut veya kapsam |
| --- | --- |
| Gerçek PostgreSQL ile API testleri | `ORDERFLOW_TEST_CONNECTION='Host=...;Username=...;Password=...' dotnet test Orderflow.slnx`. Test hesabı `CREATEDB` yetkisiyle her test için ayrı geçici veritabanı açar. |
| Angular birim ve derleme | `npm --prefix web ci`, `npm --prefix web run build`, `npm --prefix web test -- --watch=false`. |
| Playwright | `cd web && npx playwright install chromium`. Temiz test verisiyle uygulamayı açıp kökten `npm --prefix web run test:e2e` çalıştırın. Depo testi için `ORDERFLOW_TEST_WAREHOUSE=1` ve gecikmeli simülatör gerekir. |
| Depo kurtarma | `node scripts/verify-warehouse.mjs` açıkça verilen iki test veritabanıyla kendi süreçlerini başlatır. API’yi depo kaydı oluştuktan sonra durdurur, yeniden başlatır ve aynı sevki doğrular. Kullanılan ortam değişkenleri [CI tanımında](.github/workflows/verify.yml). |

[GitHub Actions](https://github.com/Emirhannz/orderflow/actions/workflows/verify.yml), 50 eşzamanlı siparişin 20 adet stokta 20 rezervasyon ve 30 bekleyen kayıt üretmesini, tarayıcı akışlarını ve depo kurtarmayı kontrol eder. Bu sayı bir doğruluk testinin beklenen sonucudur. Uygulama tek depo ve tam sipariş sevkiyle çalışır.
