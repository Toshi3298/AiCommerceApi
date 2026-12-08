# AiCommerce API

**Türkçe** | [English](README.en.md)

Yapay zekâ destekli bir e-ticaret uygulamasının backend'i. Klasik mağaza işlerini (ürün, kategori, sepet, sipariş, yönetim paneli) yapar. Bunlara ek olarak iki yapay zekâ özelliği vardır:

- **Doğal dille ürün arama:** Örneğin "20 bin TL altı en ucuz Samsung telefon" yazılır, sistem ürünleri bulur.
- **Bia alışveriş asistanı:** Sohbet eden bir ajandır. Ürün arar, detay gösterir ve sepete ekleme hazırlar. Sepete ekleme kullanıcı onaylamadan yapılmaz.

Arayüz ayrı bir repodadır: [AiCommerceClient](https://github.com/Toshi3298/AiCommerceClient).

## Kullanılan teknolojiler

| Alan | Teknoloji |
|---|---|
| Çatı | .NET 8, ASP.NET Core Web API |
| Veritabanı | SQL Server, Entity Framework Core 8 (code-first migration) |
| Mimari | CQRS: MediatR + FluentValidation (ValidationBehavior pipeline) |
| Kimlik doğrulama | JWT Bearer, rol tabanlı yetki (`User`, `Admin`) |
| Yapay zekâ | [Ollama](https://ollama.com), yerelde çalışan `qwen2.5-coder:7b` modeli |
| Dokümantasyon | Swagger (Development ortamında) |

## Klasör yapısı

```
Controllers/    HTTP uç noktaları (Auth, Products, Categories, Cart, Orders, AiSearch, Admin/*)
Features/       CQRS komutları ve sorguları, özellik bazında (Auth, Products, Carts, Orders, Admin, AiSearch, BiaAgent)
Models/         EF Core varlıkları (AppUser, Product, Category, Cart, Order ...)
Dtos/           İstek ve cevap modelleri
Data/           DbContext ve başlangıç verisi (Seed/DatabaseSeeder.cs)
Migrations/     EF Core migration dosyaları
Services/       JWT ve yapay zekâ servisleri (SQL üretici, SQL güvenlik kontrolü, sorgu çalıştırıcı)
Prompts/        Modele giden talimat metinleri (.md)
Common/         Ortak cevap tipi (ApiResponse), sayfalama, hata middleware'i, doğrulama pipeline'ı
```

## Yapay zekâ nasıl çalışıyor

### 1. Filtre tabanlı arama (`POST /api/ai-search/filter-search`)

1. Model, kullanıcının cümlesini bir **filtre nesnesine** çevirir: kategori, marka, fiyat aralığı, stok, sıralama.
2. Sorguyu modelin yazdığı SQL değil, kod kurar (EF Core ile).

Bu yöntem güvenlidir, çünkü model veritabanına doğrudan erişmez. Talimat metni: `Prompts/AiProductFilterPrompt.md`.

### 2. SQL üreten arama (`POST /api/ai-search`)

Model doğrudan SQL yazar. Bu daha eski bir yöntemdir. SQL çalıştırılmadan önce `SqlSecurityService` şunları kontrol eder:

- yalnızca `SELECT` sorgusuna izin verir;
- tehlikeli anahtar kelimeleri yasaklar (`DROP`, `DELETE` ...);
- tek bir sorguya izin verir;
- yalnızca izinli tablolara erişime izin verir;
- `TOP (1-50)` sınırını zorunlu tutar.

Sorgu ayrı bir **salt okunur** bağlantıyla çalışır (`AiReadOnlyConnection`).

### 3. Bia asistanı (`POST /api/bia/chat`)

1. Model her mesajda yalnızca **hangi aracın çalışacağını** seçer:

   | Araç | Ne işe yarar |
   |---|---|
   | `search_products` | ürün arar |
   | `get_product_details` | ürün detayını getirir |
   | `search_then_get_details` | arar, bulunan ürünün detayını getirir |
   | `get_previous_product_details` | önceki ürünün detayını getirir |
   | `prepare_add_to_cart` | sepete ekleme hazırlar |
   | `confirm_pending_action` | bekleyen işlemi onaylar |
   | `cancel_pending_action` | bekleyen işlemi iptal eder |

2. Seçilen aracı kod çalıştırır.
3. Sohbet geçmişi bellekte tutulur. Böylece "bunun detayını göster" gibi önceki mesaja atıf yapan sorular anlaşılır.
4. Sepete ekleme önce **bekleyen işlem** olarak hazırlanır. Kullanıcı onaylarsa yapılır.

Talimat metni: `Features/BiaAgent/Prompts/BiaActionPlannerPrompt.md`.

## Kurulum

### Gerekenler

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server (yerel kurulum veya Docker)
- [Ollama](https://ollama.com) ve model:

  ```bash
  ollama pull qwen2.5-coder:7b
  ```

### Ayarlar

`appsettings.json` içinde gizli değerler boş bırakılmıştır. Bunları **user-secrets** ile girin; repoya yazmayın:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Database=AiCommerce;User Id=...;Password=...;TrustServerCertificate=True"
dotnet user-secrets set "ConnectionStrings:AiReadOnlyConnection" "<yalnızca SELECT yetkisi olan kullanıcı ile bağlantı>"
dotnet user-secrets set "Jwt:Key" "<en az 32 karakterlik rastgele bir anahtar>"
```

Ollama adresi ve model adı `appsettings.json` içindeki `Ollama` bölümündedir (varsayılan `http://localhost:11434/`).

### Çalıştırma

```bash
dotnet tool install --global dotnet-ef   # bir kere
dotnet ef database update                # tabloları oluşturur
dotnet run
```

- API adresi: `http://localhost:5041`. Swagger: `http://localhost:5041/swagger`.
- İlk açılışta örnek kategoriler ve ürünler eklenir.
- Swagger'da kilitli uç noktaları denemek için **Authorize** butonuna `login` cevabındaki token'ı girin.
- Hazır istek örnekleri `AiCommerceApi.http` dosyasındadır.

### Admin kullanıcı

Kayıt olan herkes `User` rolüyle açılır. Bir kullanıcıyı admin yapmak için veritabanında rolünü değiştirin:

```sql
UPDATE Users SET Role = 'Admin' WHERE Email = 'ornek@mail.com';
```

## Uç noktalar (özet)

| Yol | Ne yapar | Yetki |
|---|---|---|
| `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/me` | kayıt, giriş, oturumdaki kullanıcı | `me` için giriş |
| `GET /api/products`, `GET /api/products/{id}` | ürün listesi (sayfalı), ürün detayı | herkes |
| `POST/PUT/DELETE /api/products` | ürün ekleme, güncelleme, silme | Admin |
| `GET /api/categories` | kategori listesi | herkes |
| `POST/PUT/DELETE /api/categories` | kategori ekleme, güncelleme, silme | Admin |
| `/api/cart`, `/api/cart/items` | sepeti görme, ürün ekleme, güncelleme, silme | giriş |
| `/api/orders` | sipariş verme, listeleme, detay | giriş |
| `POST /api/ai-search`, `/interpret`, `/filter-search` | yapay zekâ ile ürün arama | herkes |
| `POST /api/bia/chat` | Bia asistanı ile sohbet | herkes (sepet işlemleri için giriş) |
| `GET /api/admin/dashboard` | panel özeti | Admin |
| `/api/admin/products`, `/api/admin/orders` | yönetim listeleri, sipariş durumu değiştirme | Admin |

Tüm cevaplar aynı `ApiResponse` kalıbında döner. Listeler sayfalıdır (`PagedResult`).
