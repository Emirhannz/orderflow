# Orderflow

Depoda 10 ürün var. Kendi sitenden 7, pazaryerinden 6 adetlik iki sipariş aynı anda geliyor. Orderflow, depo ekibinin hangi siparişe stok ayrıldığını, hangisinin beklediğini ve iptal ya da sevk sonrasında kaç ürün kaldığını takip edeceği bir operasyon paneli.

Planlanan demo iki aşamalı. Önce siparişlerin aynı stoğu paylaşmasını, iptali ve sevki ele alacağız. Sonra depo sistemi gönderimi kaydettiği halde yanıt kaybolursa, aynı referansla güvenli tekrar denemeyi göstereceğiz.

## Bugünkü durum

Bu ilk commit’te ASP.NET Core 11 API iskeleti ve Angular 22 çalışma alanı var. Angular ekranı geliştirme proxy’si üzerinden API’nin sağlık uç noktasına ulaşır. Sipariş iş kuralları, veritabanı ve depo simülatörü sonraki geliştirme adımlarında gelir.

| Dizin | İçerik |
| --- | --- |
| `src/Orderflow.Api` | .NET giriş noktası ve `/api/health` |
| `web` | Angular çalışma alanı |
| `samples` ve `tests` | Sipariş örnekleri ve proje testleri için ayrılan dizinler |

## İlk açılış

.NET 11 SDK ve Node.js 24.15 veya uyumlu bir Node sürümü gerekir. Proje kökünde API’yi açın.

```sh
dotnet run --project src/Orderflow.Api --urls http://127.0.0.1:5271
```

SDK Mac’te `~/.dotnet` altında kuruluysa `dotnet` yerine `~/.dotnet/dotnet` komutunu kullanabilirsiniz. İkinci terminalde arayüzü başlatın.

```sh
cd web
npm ci
npm start
```

[Orderflow arayüzünü](http://127.0.0.1:4200) açın. API çalışıyorsa bağlantı durumu **Bağlı** olur. [Sağlık uç noktası](http://127.0.0.1:5271/api/health) doğrudan açıldığında `Healthy` döndürür.
