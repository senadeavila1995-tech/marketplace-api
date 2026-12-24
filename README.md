# Marketplace API

ASP.NET Core Web API for a full-stack marketplace platform. The backend provides authentication, catalog management, stores, orders, payments, promotions, and user management.

## Technology Stack

- .NET 8 / ASP.NET Core Web API
- Entity Framework Core 8
- MySQL with Pomelo
- JWT Bearer Authentication
- BCrypt password hashing
- Swagger / OpenAPI
- Google Gmail API with OAuth 2.0
- Web Push notifications

## Main Features

- User registration and login, including Google authentication.
- JWT-based authentication and role-aware authorization.
- Product, category, store, and user management.
- Order checkout, cancellation, shipping, and receipt confirmation.
- Payment consultation, confirmation, and release endpoints.
- Promotion management and active promotion queries.
- Browser push subscription management.
- Background worker for promotion notifications.
- Email delivery through the Gmail API.

## Repository Structure

```text
Controllers/
Data/
DTOs/
Models/
Services/
database/
tools/
Program.cs
Marketplace.API.csproj
appsettings.example.json
```

## Requirements

- .NET 8 SDK
- MySQL 8 or compatible version
- Google Cloud OAuth credentials for Gmail functionality

## Local Setup

### 1. Clone the repository

```bash
git clone https://github.com/senadeavila1995-tech/marketplace-api.git
cd marketplace-api
```

### 2. Create the local database

The main SQL script creates the `marketplace_db` database and its tables.

```bash
mysql -u root -p < database/marketplace.sql
```

The separate `database/marketplace_test.sql` script is intended for the test database. Do not import it into a production database.

### 3. Configure application settings

Create a local `appsettings.json` from the example:

```powershell
Copy-Item appsettings.example.json appsettings.json
```

Edit the local file and configure:

- MySQL connection string.
- A strong, unique JWT signing key.
- JWT issuer and audience.

Never commit `appsettings.json` or real credentials.

### 4. Configure Gmail OAuth

The application registers `GmailEmailService` as its email provider.

Configure a Google OAuth 2.0 client and place its credentials file at:

```text
Credentials/credentials.json
```

The OAuth token is stored locally under:

```text
Credentials/token/
```

Both paths are excluded from Git. Never publish OAuth credentials or tokens.

### 5. Configure Web Push

To enable push notifications, provide the VAPID settings through a secure local configuration source:

```text
Vapid:PublicKey
Vapid:PrivateKey
Vapid:Subject
```

Do not publish the private key.

### 6. Run the API

```bash
dotnet restore
dotnet build
dotnet run --launch-profile http
```

The standard local API address is:

```text
http://localhost:5000
```

Swagger UI:

```text
http://localhost:5000/swagger
```

Swagger is enabled in the Development environment.

## API Routes

| Area | Base route |
|---|---|
| Authentication | `/api/Auth` |
| Categories | `/api/Categories` |
| Products | `/api/Product` |
| Orders | `/api/orders` |
| Payments | `/api/payments` |
| Promotions | `/api/Promotions` |
| Push subscriptions | `/api/PushSubscriptions` |
| Stores | `/api/Stores` |
| Users | `/api/User` |
| Health/test | `/api/test` |

See Swagger for the available operations, request schemas, and response details.

## Frontend

The companion React application is available here:

[Marketplace Frontend](https://github.com/senadeavila1995-tech/marketplace-frontend)

## Security Notes

- Keep database passwords and JWT signing keys private.
- Never commit OAuth credentials or generated tokens.
- Use HTTPS and production-grade secret management when deploying.
- Configure allowed frontend origins appropriately for each environment.

## Author

Jesus Daniel de Avila Niebles

GitHub: [senadeavila1995-tech](https://github.com/senadeavila1995-tech)