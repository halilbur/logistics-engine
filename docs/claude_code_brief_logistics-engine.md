# Logistics Engine — Geliştirme Görev Brief'i (Claude Code için)

## Amaç
Mevcut .NET 8 modular monolith'i (Logistics.Api + Modules.Ordering + Modules.Shipping + Shared)
gerçek bir distributed-systems vitrinine dönüştür: Kafka tabanlı event-driven entegrasyon, saga,
observability, Kubernetes ve Terraform. Hedef: backend mülakatlarında savunulabilir, README ile
belgelenmiş, lokalde çalışır bir referans proje.

## Çalışma şekli (önce bunu yap)
1. Repoyu incele: `src/`, `compose.yaml`, `Directory.Packages.props`, mevcut Ordering sipariş akışı.
2. Aşağıdaki fazlardan **faz faz bir uygulama planı** çıkar ve bana onaylat (henüz kod yazma).
3. Onaydan sonra her fazı küçük, test edilebilir adımlarla uygula.

## Kurallar / kısıtlar
- Mevcut Ordering sipariş akışını bozma.
- Her şey `docker compose up` ile lokalde çalışabilir kalsın; sırlar/connection string'ler env'den.
- Her özellik için unit + integration test yaz (integration testlerde Testcontainers kullan).
- Bir özelliği "tamam" saymak için: çalışıyor + testleri geçiyor + README'de "nasıl çalıştırılır" var.
- Yarım/sahte bırakma; uydurma kütüphane veya yapı kullanma.

---

## Faz 1 — Kafka + Saga  (en yüksek öncelik)
- `compose.yaml`'a Kafka ekle (KRaft modu, Zookeeper'sız).
- Ordering: mevcut Outbox kayıtlarını okuyup `OrderCreated` event'ini Kafka'ya publish eden bir
  relay/background service ekle (outbox dispatcher).
- Shipping: `OrderCreated` event'ini consume edip Shipment oluşturan bir consumer ekle.
- Sipariş -> sevkiyat akışı için bir saga ekle (choreography ya da basit orchestration) +
  başarısızlıkta compensation adımı.
- Consumer'ları idempotent yap (aynı event iki kez gelince tek sonuç); retry + dead-letter queue (DLQ) ekle.
- **Kabul kriteri:** Lokalde sipariş oluşturunca Kafka üzerinden Shipping'de sevkiyat oluşuyor;
  aynı event iki kez işlenince tek sevkiyat kalıyor; hata senaryosu DLQ'ya düşüyor;
  Kafka+Postgres içeren integration testleri yeşil.

## Faz 2 — Observability (Prometheus + Grafana)
- API'ye OpenTelemetry ekle: metrics ve (opsiyonel) traces.
- `compose.yaml`'a Prometheus + Grafana ekle; en az 1 dashboard (req/sn, hata oranı, consumer lag).
- (Opsiyonel) trace için Jaeger veya Tempo.
- **Kabul kriteri:** Grafana'da çalışan en az 1 dashboard; README'ye ekran görüntüsü + nasıl açılacağı.

## Faz 3 — Kubernetes
- API + Kafka + Postgres (+ Prometheus/Grafana) için k8s manifest'leri ya da bir Helm chart yaz.
- `kind` veya `minikube` üzerinde çalıştır; resource requests/limits ve liveness/readiness probe ekle.
- **Kabul kriteri:** `kind` cluster'da uçtan uca çalışıyor; README'de deploy adımları.

## Faz 4 — Terraform (Azure IaC)
- Terraform ile küçük bir Azure altyapısı tanımla: resource group + AKS + Azure Database for PostgreSQL
  (+ opsiyonel container registry).
- Değişkenler ve state düzgün ayrılmış olsun.
- **Kabul kriteri:** `terraform plan` temiz çalışıyor; README'de IaC bölümü.
  (Gerçekten `apply` etmek istemezsen `plan` + dökümantasyon da yeterli.)

## Faz 5 — Elasticsearch  (opsiyonel, düşük öncelik)
- Sipariş/ürün araması için Elasticsearch ekle. İlanda sadece örnek olduğu için en sona bırak.

---

## Her faz sonunda
- README'yi güncelle (yeni mimari + nasıl çalıştırılır + testler).
- Bana kısa bir özet ver: ne eklendi, nasıl çalışır, hangi testler eklendi.

## Çalışma sırası
Faz 1 -> 2 -> 3 -> 4 (5 opsiyonel). Her faz bağımsız bitirilebilir; bir fazı bitir, sonra diğerine geç.
