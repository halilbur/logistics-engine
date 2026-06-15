# Logistics Engine

Logistics Engine, .NET 8 ile geliştirilen modüler bir lojistik servis iskeletidir. Çözüm, HTTP API katmanı ile iş alanı modüllerini ayrı projeler halinde tutar ve veri kalıcılığı için PostgreSQL + Entity Framework Core kullanır.

Bu repodaki aktif HTTP yüzeyi Ordering modülündeki sipariş oluşturma akışıdır. Shipping modülü ve bazı feature klasörleri ise henüz uygulama kodu tamamlanmamış modül iskeletleri olarak yer alır.

## Mimari

Proje, tek solution içinde modüler monolith yaklaşımına yakın bir yapı kullanır:

```text
Logistics.sln
├── compose.yaml
├── Directory.Packages.props
├── src
│   ├── Logistics.Api
│   ├── Logistics.Contracts
│   ├── Logistics.Modules.Ordering
│   ├── Logistics.Modules.Shipping
│   └── Logistics.Shared
└── tests
    ├── Logistics.UnitTests
    └── Logistics.IntegrationTests
```

| Katman | Proje | Sorumluluk |
| --- | --- | --- |
| API | `src/Logistics.Api` | ASP.NET Core uygulaması, Swagger/OpenAPI kurulumu, global exception handling ve modül endpoint kayıtları |
| Ordering modülü | `src/Logistics.Modules.Ordering` | Sipariş domain modeli, `POST /api/orders` endpoint'i, MediatR handler'ı, EF Core DbContext ve migration |
| Shipping modülü | `src/Logistics.Modules.Shipping` | Shipping domain ve DbContext iskeleti; API'ye bağlı olsa da endpoint/modül kaydı henüz yok |
| Shared | `src/Logistics.Shared` | Ortak soyutlamalar; şu anda `IScopedService` marker interface'i içerir |
| Contracts | `src/Logistics.Contracts` | Modüller arası paylaşılan olay sözleşmeleri (`OrderCreated`) |
| Testler | `tests/Logistics.UnitTests`, `tests/Logistics.IntegrationTests` | Birim testleri ve Testcontainers tabanlı entegrasyon testleri |
| Infrastructure | `compose.yaml` | PostgreSQL 16 Alpine servisi ve kalıcı volume tanımı |

### Mevcut Akış

`Logistics.Api`, Ordering modülünü kaydeder ve `MapOrderingEndpoints()` ile sipariş endpoint'ini açar.

```http
POST /api/orders
```

Örnek istek:

```json
{
  "customerId": "11111111-1111-1111-1111-111111111111",
  "items": [
    {
      "productId": "22222222-2222-2222-2222-222222222222",
      "quantity": 2,
      "price": 49.90
    }
  ]
}
```

Handler, `Order.Create(...)` ile siparişi oluşturur, kalemleri ekler ve aynı `SaveChangesAsync` çağrısında hem siparişi hem de bir `OrderCreated` outbox kaydını (`ordering.OutboxMessages`) atomik olarak PostgreSQL'e yazar. Yanıt olarak oluşturulan `orderId` döner.

### Veritabanı Şeması

Ordering modülü EF Core migration ile `ordering` şemasını oluşturur.

| Tablo | Açıklama |
| --- | --- |
| `ordering.Orders` | Sipariş kimliği, müşteri kimliği, oluşturulma tarihi ve sipariş durumu |
| `ordering.OrderItem` | Sipariş kalemleri; ürün, adet, fiyat ve sipariş ilişkisi |
| `ordering.OutboxMessages` | Transactional outbox; olay tipi, JSON (`jsonb`) payload, oluşturulma ve işlenme zamanı (`ProcessedAt`, `IS NULL` üzerinde kısmi index) |

Shipping modülü artık çalışır durumda: `InitialShipping` migration'ı `shipping` şemasında `Shipments` ve `ProcessedMessages` (idempotency inbox) tablolarını oluşturur; `orders.events` topic'ini idempotent şekilde tüketip her `OrderCreated` için bir `Shipment` yaratan bir consumer içerir (`Logistics.Worker.Shipping` host'u çalıştırır). HTTP endpoint'leri henüz yoktur.

## Tech Stack

| Teknoloji | Kullanım | Sürüm / Not |
| --- | --- | --- |
| .NET | API ve modül projeleri | `net8.0` |
| ASP.NET Core Minimal APIs | HTTP endpoint tanımları | `Logistics.Api`, `PlaceOrderEndpoint` |
| Entity Framework Core | ORM ve migration yönetimi | `8.0.11` |
| Npgsql EF Core Provider | PostgreSQL bağlantısı | `8.0.11` |
| PostgreSQL | Veritabanı | Docker image: `postgres:16-alpine` |
| MediatR | Command/handler akışı | `12.4.1` |
| Scrutor | DI/service scanning için paket referansı | `4.2.2` |
| Swashbuckle | Swagger/OpenAPI UI | `6.6.2` |
| Docker Compose | Lokal PostgreSQL ortamı | `compose.yaml` |
| Central Package Management | Paket sürümü yönetimi | `Directory.Packages.props` |

## Kurulum

### Gereksinimler

- .NET SDK 8
- Docker ve Docker Compose
- EF Core CLI aracı (`dotnet-ef`)

EF Core CLI yüklü değilse:

```powershell
dotnet tool install --global dotnet-ef
```

### 1. Veritabanı Ortam Değişkenlerini Tanımla

`compose.yaml`, PostgreSQL kullanıcı adı ve parolasını ortam değişkenlerinden okur. Kök dizinde `.env` dosyası oluşturabilirsiniz:

```env
DB_USERNAME=logistics
DB_PASSWORD=logistics
```

### 2. PostgreSQL'i Başlat

```powershell
docker compose up -d postgres
```

PostgreSQL varsayılan olarak `localhost:5432` üzerinden erişilebilir. Veritabanı adı compose dosyasında `logistics_db` olarak tanımlıdır.

### 3. API Bağlantı Dizesini Ayarla

`Logistics.Api` projesi `ConnectionStrings:Database` değerini bekler. PowerShell için örnek:

```powershell
$env:ConnectionStrings__Database="Host=localhost;Port=5432;Database=logistics_db;Username=logistics;Password=logistics"
```

Alternatif olarak user-secrets kullanılabilir:

```powershell
dotnet user-secrets set "ConnectionStrings:Database" "Host=localhost;Port=5432;Database=logistics_db;Username=logistics;Password=logistics" --project src/Logistics.Api
```

### 4. Bağımlılıkları Geri Yükle ve Derle

```powershell
dotnet restore Logistics.sln
dotnet build Logistics.sln
```

### 5. Ordering Migration'ını Uygula

```powershell
dotnet ef database update `
  --project src/Logistics.Modules.Ordering `
  --startup-project src/Logistics.Api `
  --context OrderingDbContext
```

### 6. API'yi Çalıştır

```powershell
dotnet run --project src/Logistics.Api --launch-profile http
```

Geliştirme profilinde Swagger UI `http://localhost:5078/swagger` adresinden açılır.

## Event flow (thin spine): Order → Shipment

Bu akış, bir siparişin Kafka üzerinden Shipping worker'ına ulaşmasını ve bir `Shipment` satırı oluşturulmasını kapsar.

### 1. Bağımlılıkları başlat

```powershell
docker compose up -d postgres kafka
```

### 2. Bağlantı dizesini her terminalde ayarla

`appsettings.json` dosyalarına bağlantı dizesi eklenmemiştir; ortam değişkeni ile sağlanması gerekir. **Aşağıdaki komutu her terminal oturumunda çalıştır:**

```powershell
$env:ConnectionStrings__Database="Host=localhost;Port=5432;Database=logistics_db;Username=logistics;Password=logistics"
```

### 3. Her iki şema için migration uygula

**Ordering:**

```powershell
dotnet ef database update `
  --project src/Logistics.Modules.Ordering `
  --startup-project src/Logistics.Api `
  --context OrderingDbContext
```

**Shipping:**

```powershell
dotnet ef database update `
  --project src/Logistics.Modules.Shipping `
  --startup-project src/Logistics.Worker.Shipping `
  --context ShippingDbContext
```

### 4. İki host'u ayrı terminallerde çalıştır

Her terminalde `ConnectionStrings__Database` ortam değişkenini ayarlamayı unutma.

**Terminal 1 — API** (Kafka bootstrap `launchSettings.json`'dan `localhost:9092` olarak gelir):

```powershell
dotnet run --project src/Logistics.Api --launch-profile http
```

**Terminal 2 — Shipping Worker** (Kafka bootstrap `appsettings.json`'dan `localhost:9092` olarak gelir):

```powershell
dotnet run --project src/Logistics.Worker.Shipping
```

### 5. Uçtan uca akışı dene

1. `http://localhost:5078/swagger` adresindeki Swagger UI üzerinden `POST /api/orders` isteği gönder.
2. `shipping."Shipments"` tablosunda o `OrderId` için bir satır oluştuğunu gözlemle.

Olay zinciri: Ordering outbox dispatcher → `orders.events` Kafka topic → Shipping idempotent consumer → `Shipment` kaydı.

> **Not:** Akış şu an tek yönlüdür. Shipment sonucu olayı, saga compensation ve DLQ henüz uygulanmamıştır; bunlar bir sonraki artışta ele alınacaktır.

## Testler

Çözüm iki test projesi içerir:

- `tests/Logistics.UnitTests` — domain ve outbox davranışları için birim testleri.
- `tests/Logistics.IntegrationTests` — Testcontainers ile gerçek bir PostgreSQL konteyneri başlatıp `POST /api/orders` akışını uçtan uca doğrulayan (sipariş + bir `OrderCreated` outbox kaydı) entegrasyon testleri.

```powershell
dotnet test Logistics.sln
```

> Entegrasyon testleri Testcontainers kullandığından **Docker'ın çalışıyor olması gerekir**. Docker kapalıyken yalnızca birim testlerini çalıştırmak için:
>
> ```powershell
> dotnet test tests/Logistics.UnitTests/Logistics.UnitTests.csproj
> ```

## Docker

Repoda PostgreSQL için çalışan bir Compose tanımı vardır:

```powershell
docker compose up -d postgres
```

`src/Logistics.Api/Dockerfile` API imajı için çok aşamalı .NET 8 build/publish tanımı içerir. Modül projelerindeki Dockerfile dosyaları şu an boş olduğundan bağımsız modül imajı üretimi tanımlı değildir.

## Geliştirme Notları

- Paket sürümleri `Directory.Packages.props` üzerinden merkezi yönetilir.
- Ordering migration geçmişi `ordering.__EFMigrationsHistory` tablosunda tutulacak şekilde yapılandırılmıştır.
- `Logistics.Api.http` dosyasında bulunan `weatherforecast` isteği mevcut API koduyla eşleşmez; aktif endpoint `POST /api/orders` şeklindedir.
- Sipariş oluşturulurken `OrderCreated` olayı, sipariş ile **aynı transaction** içinde `ordering.OutboxMessages` tablosuna yazılır (transactional outbox).
- Birim ve entegrasyon testleri `tests/` altında yer alır; entegrasyon testleri Testcontainers ile çalışır (bkz. Testler bölümü).

## Roadmap

Ayrıntılı yol haritası `docs/ROADMAP.md` dosyasındadır. Kısa özet:

- Outbox kayıtlarını Kafka'ya yayınlayan dispatcher ve Shipping tüketicisini eklemek (event-driven akış).
- Ordering modülündeki hazır feature klasörleri için `CancelOrder` ve `GetOrderDetails` akışlarını uygulamak.
- Shipping modülünü API startup akışına dahil etmek ve `CreateShipment`, `AssignCarrier`, `UpdateTracking` feature klasörlerini gerçek endpoint/handler koduyla tamamlamak.
- Shipping modülü için EF Core migration oluşturmak.
- `Logistics.Api.http` dosyasını mevcut endpointlerle uyumlu hale getirmek.
