# Logistics Engine

Logistics Engine, .NET 8 ile geliştirilen modüler bir lojistik servis iskeletidir. Çözüm, HTTP API katmanı ile iş alanı modüllerini ayrı projeler halinde tutar ve veri kalıcılığı için PostgreSQL + Entity Framework Core kullanır.

Bu repodaki aktif HTTP yüzeyi Ordering modülündeki sipariş oluşturma akışıdır. Shipping modülü ve bazı feature klasörleri ise henüz uygulama kodu tamamlanmamış modül iskeletleri olarak yer alır.

## Mimari

Proje, tek solution içinde modüler monolith yaklaşımına yakın bir yapı kullanır:

```text
Logistics.sln
├── compose.yaml
├── Directory.Packages.props
└── src
    ├── Logistics.Api
    ├── Logistics.Modules.Ordering
    ├── Logistics.Modules.Shipping
    └── Logistics.Shared
```

| Katman | Proje | Sorumluluk |
| --- | --- | --- |
| API | `src/Logistics.Api` | ASP.NET Core uygulaması, Swagger/OpenAPI kurulumu, global exception handling ve modül endpoint kayıtları |
| Ordering modülü | `src/Logistics.Modules.Ordering` | Sipariş domain modeli, `POST /api/orders` endpoint'i, MediatR handler'ı, EF Core DbContext ve migration |
| Shipping modülü | `src/Logistics.Modules.Shipping` | Shipping domain ve DbContext iskeleti; API'ye bağlı olsa da endpoint/modül kaydı henüz yok |
| Shared | `src/Logistics.Shared` | Ortak soyutlamalar; şu anda `IScopedService` marker interface'i içerir |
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

Handler, `Order.Create(...)` ile siparişi oluşturur, kalemleri ekler ve `OrderingDbContext` üzerinden PostgreSQL'e kaydeder. Yanıt olarak oluşturulan `orderId` döner.

### Veritabanı Şeması

Ordering modülü EF Core migration ile `ordering` şemasını oluşturur.

| Tablo | Açıklama |
| --- | --- |
| `ordering.Orders` | Sipariş kimliği, müşteri kimliği, oluşturulma tarihi ve sipariş durumu |
| `ordering.OrderItem` | Sipariş kalemleri; ürün, adet, fiyat ve sipariş ilişkisi |

Shipping modülü `shipping` şeması ve `Shipments` tablo eşlemesini içeren bir DbContext iskeletine sahiptir, ancak migration ve endpoint akışı henüz tamamlanmamıştır.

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

> Not: `src/Logistics.Api/Program.cs` dosyasında middleware ve endpoint kayıtları yapılmış olsa da uygulama host'unun çalışması için `app.Run()` çağrısının bulunması gerekir. Bu çağrı eklenmeden API süreci HTTP isteklerini dinlemeye başlamaz.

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
- Test projesi bu repoda bulunmamaktadır.

## Roadmap

Bu roadmap, repoda mevcut klasörler, proje referansları ve kod iskeletleri üzerinden çıkarılmıştır:

- API bootstrap akışını tamamlamak için `app.Run()` çağrısını eklemek.
- Ordering modülündeki hazır feature klasörleri için `CancelOrder` ve `GetOrderDetails` akışlarını uygulamak.
- Shipping modülünü API startup akışına dahil etmek ve `CreateShipment`, `AssignCarrier`, `UpdateTracking` feature klasörlerini gerçek endpoint/handler koduyla tamamlamak.
- Shipping modülü için EF Core migration oluşturmak.
- `Logistics.Api.http` dosyasını mevcut endpointlerle uyumlu hale getirmek.
- Sipariş oluşturma ve domain davranışları için test projeleri eklemek.
