# AiCommerce API

[Türkçe](README.md) | **English**

The backend of an AI-powered e-commerce application. It covers the usual store features (products, categories, cart, orders, admin panel) and adds two AI features:

- **Natural-language product search:** type something like "cheapest Samsung phone under 20,000 TL" and get matching products.
- **Bia shopping assistant:** a conversational agent that searches products, shows details and prepares add-to-cart actions. Nothing is added to the cart until the user confirms.

The frontend lives in a separate repository: [AiCommerceClient](https://github.com/Toshi3298/AiCommerceClient).

## Tech stack

| Area | Technology |
|---|---|
| Framework | .NET 8, ASP.NET Core Web API |
| Database | SQL Server, Entity Framework Core 8 (code-first migrations) |
| Architecture | CQRS with MediatR + FluentValidation (ValidationBehavior pipeline) |
| Authentication | JWT Bearer, role-based authorization (`User`, `Admin`) |
| AI | [Ollama](https://ollama.com) running `qwen2.5-coder:7b` locally |
| Docs | Swagger (Development environment) |

## Project structure

```
Controllers/    HTTP endpoints (Auth, Products, Categories, Cart, Orders, AiSearch, Admin/*)
Features/       CQRS commands and queries, grouped by feature (Auth, Products, Carts, Orders, Admin, AiSearch, BiaAgent)
Models/         EF Core entities (AppUser, Product, Category, Cart, Order ...)
Dtos/           Request and response models
Data/           DbContext and seed data (Seed/DatabaseSeeder.cs)
Migrations/     EF Core migrations
Services/       JWT and AI services (SQL generator, SQL security check, query executor)
Prompts/        Prompt files sent to the model (.md)
Common/         Shared response type (ApiResponse), pagination, error middleware, validation pipeline
```

## How the AI works

### 1. Filter-based search (`POST /api/ai-search/filter-search`)

1. The model turns the user's sentence into a **filter object**: category, brand, price range, stock, sorting.
2. The code builds the query from that filter with EF Core. The model never writes SQL here.

This is the safe approach, because the model has no direct access to the database. Prompt: `Prompts/AiProductFilterPrompt.md`.

### 2. SQL-generating search (`POST /api/ai-search`)

The model writes SQL directly. This is the older approach. Before the SQL runs, `SqlSecurityService` checks that:

- only `SELECT` statements are allowed;
- dangerous keywords are rejected (`DROP`, `DELETE` ...);
- there is a single statement;
- only whitelisted tables are used;
- a `TOP (1-50)` limit is present.

The query runs over a separate **read-only** connection (`AiReadOnlyConnection`).

### 3. Bia assistant (`POST /api/bia/chat`)

1. For each message, the model only picks **which tool to run**:

   | Tool | Purpose |
   |---|---|
   | `search_products` | search products |
   | `get_product_details` | get a product's details |
   | `search_then_get_details` | search, then show the found product's details |
   | `get_previous_product_details` | show details of the previously mentioned product |
   | `prepare_add_to_cart` | prepare an add-to-cart action |
   | `confirm_pending_action` | confirm the pending action |
   | `cancel_pending_action` | cancel the pending action |

2. The code runs the selected tool.
3. Conversation history is kept in memory, so follow-ups like "show me the details of that one" work.
4. Add-to-cart is first stored as a **pending action** and only runs after the user confirms. Cart actions require login.

Prompt: `Features/BiaAgent/Prompts/BiaActionPlannerPrompt.md`.

## Getting started

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server (local install or Docker)
- [Ollama](https://ollama.com) and the model:

  ```bash
  ollama pull qwen2.5-coder:7b
  ```

### Configuration

Secrets are left empty in `appsettings.json`. Set them with **user-secrets** and never commit them:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Database=AiCommerce;User Id=...;Password=...;TrustServerCertificate=True"
dotnet user-secrets set "ConnectionStrings:AiReadOnlyConnection" "<connection with a SELECT-only user>"
dotnet user-secrets set "Jwt:Key" "<random key, at least 32 characters>"
```

The Ollama URL and model name are in the `Ollama` section of `appsettings.json` (default `http://localhost:11434/`).

### Run

```bash
dotnet tool install --global dotnet-ef   # once
dotnet ef database update                # creates the tables
dotnet run
```

- API: `http://localhost:5041`. Swagger: `http://localhost:5041/swagger`.
- Sample categories and products are seeded on first start.
- To call protected endpoints in Swagger, click **Authorize** and paste the token from the `login` response.
- Ready-made requests are in `AiCommerceApi.http`.

### Admin user

Every registered user gets the `User` role. To make someone an admin, change the role in the database:

```sql
UPDATE Users SET Role = 'Admin' WHERE Email = 'example@mail.com';
```

## Endpoints (summary)

| Path | What it does | Access |
|---|---|---|
| `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/me` | register, log in, current user | login for `me` |
| `GET /api/products`, `GET /api/products/{id}` | product list (paged), product details | public |
| `POST/PUT/DELETE /api/products` | create, update, delete products | Admin |
| `GET /api/categories` | category list | public |
| `POST/PUT/DELETE /api/categories` | create, update, delete categories | Admin |
| `/api/cart`, `/api/cart/items` | view cart, add, update, remove items | login |
| `/api/orders` | place, list and view orders | login |
| `POST /api/ai-search`, `/interpret`, `/filter-search` | AI product search | public |
| `POST /api/bia/chat` | chat with Bia | public (login for cart actions) |
| `GET /api/admin/dashboard` | dashboard summary | Admin |
| `/api/admin/products`, `/api/admin/orders` | admin lists, change order status | Admin |

All responses use the same `ApiResponse` shape. Lists are paged (`PagedResult`).
