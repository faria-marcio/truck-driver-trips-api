# truck-driver-trips-api

ASP.NET Core 11 REST API backend for truck-driver trip logging.

## Features

- JWT authentication with password hashing stored in DynamoDB
- Role-based authorization (`Driver`, `Admin`)
- Admin-managed trucks with one current driver assignment per truck
- Driver truck list/current assignment endpoints for trip entry defaults
- Trip CRUD with strict ownership rules in backend
- Consistent error responses using `ProblemDetails`
- DynamoDB persistence for local DynamoDB Local and AWS deployments
- Scalar API reference and OpenAPI document in development

## Prerequisites

- .NET SDK 11.0.100+
- Aspire CLI 17.0.x (for the distributed AppHost)
- Docker-compatible container runtime (for DynamoDB Local)

The backend solution targets `net11.0` across the API, AppHost, ServiceDefaults, and test projects.
It uses Microsoft ASP.NET Core 11.0.0 packages, Service Discovery/Http Resilience 11.0.1,
Aspire 17.0.0 packages, `Aspire.Hosting.AWS` 13.7.4, AWS DynamoDB SDK 4.1.0.3, and Scalar
3.3.0. No frontend project files are changed by this migration.

`Aspire.Hosting.AWS` 13.7.4 is the latest published AWS integration package found locally.
Its package assets target the existing net10.0/net8.0 families rather than a net11.0-specific
asset group, but it restores, builds, and ran successfully with the .NET 11 AppHost. Direct
`Aspire.Hosting.Redis` and `Aspire.Hosting.Valkey` references are aligned to 17.0.0 to avoid
mixed Aspire hosting package families.

## Project structure

- `/src/TruckDriverTrips.Api` - API project
- `/src/TruckDriverTrips.AppHost` - Aspire orchestration project
- `/src/TruckDriverTrips.ServiceDefaults` - shared health checks and OpenTelemetry defaults
- `/tests/TruckDriverTrips.Api.Tests` - focused integration tests

## Configuration

Settings are read from `appsettings*.json` and environment variables.

### Local JWT and auth configuration

For local Aspire runs, set the two secret AppHost parameters used by the API and Next.js:

- `Parameters:jwt-key`
- `Parameters:nextauth-secret`

The API issuer and audience are explicitly set to `truck-driver-trips-local` by the AppHost.
Geoapify is optional; only set `Parameters:geoapify-api-key` if location search or route
distance requests should call the Geoapify API.

Use environment variables in non-local environments:

- `Jwt__Key` (minimum 32 chars; never commit real secrets)
- `Jwt__Issuer`
- `Jwt__Audience`
- `Jwt__AccessTokenMinutes`
- `Geoapify__ApiKey`
- `AllowedHosts` (for example, `api.example.com`)

The development JWT signing key is intentionally not stored in `appsettings.Development.json`.
Configure it through Aspire user-secrets or `Jwt__Key` before starting the API directly.

## Complete local setup: 3 steps

Run these commands from the repository root.

**1. Restore/build and confirm the sibling frontend checkout**

```bash
dotnet restore TruckDriverTrips.slnx
dotnet build TruckDriverTrips.slnx
```

The AppHost searches for `truck-driver-trips-web` beside the repository layout. If multiple
checkouts are present, set `Frontend__Path` to the intended
frontend directory before starting Aspire.

**2. Configure local-only user secrets**

```bash
dotnet user-secrets --project src/TruckDriverTrips.AppHost set Parameters:jwt-key "local-development-jwt-key-with-at-least-32-characters"
dotnet user-secrets --project src/TruckDriverTrips.AppHost set Parameters:nextauth-secret "local-development-nextauth-secret-with-at-least-32-characters"
```

Optionally set Geoapify after the two required secrets:

```bash
dotnet user-secrets --project src/TruckDriverTrips.AppHost set Parameters:geoapify-api-key "your-geoapify-api-key"
```

If more than one frontend checkout exists, configure the intended checkout explicitly:

```powershell
$env:Frontend__Path="C:\path\to\truck-driver-trips-web"
```

**3. Start the complete stack**

```bash
aspire start --non-interactive --isolated --apphost src/TruckDriverTrips.AppHost/TruckDriverTrips.AppHost.csproj
```

Aspire starts DynamoDB Local, the API, and sibling Next.js frontend. DynamoDB Local persists
local data in the container-backed DynamoDB resource. Cognito is not emulated in this local
path; local auth continues to use the API's JWT endpoints.

In Development, the pinned DynamoDB admin UI is exposed as the `dynamodb-admin` resource in the
Aspire dashboard.
Open it from the resource URL shown by `aspire describe` (for the current run:
**http://localhost:51382**). Aspire assigns a non-conflicting managed host port. The UI uses only
dummy local AWS credentials and the Aspire-managed DynamoDB Local container network endpoint;
no real AWS credentials or AWS account access are required.

## Aspire resource wiring

The C# AppHost at `/src/TruckDriverTrips.AppHost` orchestrates DynamoDB Local, the API, and
the sibling Next.js frontend. It searches parent directories
for a `truck-driver-trips-web` checkout, which supports both a normal repository layout
(`..\truck-driver-trips-web`) and this repository's nested worktree layout
(`..\..\..\truck-driver-trips-web` from the API repository root). It does not modify that
repository and fails clearly if no checkout is found.

Aspire injects the API HTTP endpoint as both `NEXT_PUBLIC_API_URL` and `API_URL`, the frontend
HTTP endpoint as `NEXTAUTH_URL`, and `NEXTAUTH_SECRET` for NextAuth. It also sets
`NEXT_PUBLIC_AUTH_MODE=local`, `NEXT_PUBLIC_LOCAL_AUTH=true`, and server-side local-auth aliases.
The API CORS policy uses the actual Aspire-managed frontend endpoint.

Geoapify configuration is passed only as an optional environment value. Missing
`Geoapify__ApiKey` does not prevent API startup; location/route calls return the existing
service error only when those endpoints are used.

## Database and migrations

DynamoDB is the only persistence store. `DYNAMODB_TABLE_NAME` identifies the single table,
and `AWS_REGION` selects the AWS region. In Aspire, `AddAWSDynamoDBLocal("dynamodb")` starts
DynamoDB Local and `WithReference(dynamodb)` injects `AWS_ENDPOINT_URL_DYNAMODB`; the API
creates the local table automatically when it is missing.

AWS deployments continue to supply `DYNAMODB_TABLE_NAME` and AWS credentials through their
existing infrastructure. The API does not create or delete deployed tables.

The table must contain these global secondary indexes before deploying the API:

- `EntityIndex`: `EntityType` (partition key), `EntitySortKey` (sort key)
- `DriverTripIndex`: `DriverKey` (partition key), `TripSortKey` (sort key)
- `UserEmailIndex`: `EmailKey` (partition key), `EmailSortKey` (sort key)

New local tables are created with these indexes automatically. Existing AWS tables are validated
at startup and the API fails with the missing index names instead of falling back to a scan.
Before switching an existing deployment, update the table through its infrastructure tooling,
backfill the index attributes on existing `TRIP#`, `TRUCK#`, and `USER#` items, wait for each
index to become `ACTIVE`, and then deploy the API. Backfill values must follow the same conventions
as `src/TruckDriverTrips.Api/Storage/DynamoDbSchema.cs`; items without index attributes are not
returned by indexed queries.

To verify the API directly while a DynamoDB Local container is already running on port 8000:

```powershell
$env:DYNAMODB_TABLE_NAME="TruckDriverTrips"
$env:AWS_REGION="us-east-1"
$env:AWS_ENDPOINT_URL_DYNAMODB="http://localhost:8000"
$env:AWS_ACCESS_KEY_ID="local"
$env:AWS_SECRET_ACCESS_KEY="local"
$env:Jwt__Key="local-development-signing-key-with-at-least-32-characters"
$env:Jwt__Issuer="truck-driver-trips-local"
$env:Jwt__Audience="truck-driver-trips-local"
dotnet run --project src/TruckDriverTrips.Api/TruckDriverTrips.Api.csproj --launch-profile http --no-build
```

## API behavior

### Auth

- `POST /api/auth/register`
  - Creates driver account, assigns `Driver` role.
  - Returns `{ token, user: { id, email, name, role } }`.
  - `409` when email already exists.
- `POST /api/auth/login`
  - Returns `{ token, user: { id, email, name, role } }`.
  - `401` for invalid credentials.

### Trips (JWT required)

- `GET /api/trips`
  - Driver: only own trips.
  - Admin: all trips.
  - Optional query filters: `from`, `to`, `truckId`, `page`, and `pageSize`.
  - The response remains a JSON array for compatibility with existing clients. Pagination is
    applied when either `page` or `pageSize` is supplied; defaults are page `1` and page size `50`.
- `GET /api/trips/summary`
  - Uses the same authorized scope and `from`, `to`, and `truckId` filters.
  - Returns `count`, `totalDistanceKm`, `totalCommissionAmount`, and weighted
    `commissionPerKm` (`totalCommissionAmount / totalDistanceKm`, or `0` when distance is zero).
- `POST /api/trips`
  - Creates a trip owned by the authenticated driver.
- `GET /api/trips/{id}` / `PUT /api/trips/{id}` / `DELETE /api/trips/{id}`
  - Allowed for owner or admin only.
  - Returns `404` when a trip is not accessible.

Create and update payload:

```json
{
  "date": "2026-08-20",
  "truckId": "c4b8f4a4-0b12-4e87-96d7-6f0f1b7c4d6a",
  "startKm": 100.0,
  "endKm": 125.0,
  "pickupLocation": "A",
  "dropoffLocation": "B",
  "commissionAmount": 125.0,
  "bolNumber": "BOL-001",
  "fuelCostAmount": 30.0,
  "waitTimeMinutes": 15,
  "notes": "Optional notes"
}
```

`truckId` is optional when creating a trip. When omitted, the API uses the authenticated
driver's active current assignment; creating without a truck ID and without an assignment is
rejected. For compatibility with manual entry, a registration number can also be supplied in
the `truckId` string. Updates retain the existing truck when `truckId` is omitted. A selected
truck must be active unless an update is retaining the trip's existing retired truck.

`endKm` must be greater than `startKm`. `distanceKm` is always derived by the server as
`endKm - startKm`; clients cannot set it. `bolNumber` and `notes` are optional. Responses also
include the server-managed `id`, `driverId`, `truckId` (stable `Guid`), `truckRegistrationNumber`,
`createdAtUtc`, `updatedAtUtc`, and integer `version`. A trip retains its truck ID after current
driver assignments change or a truck is retired.
The previous `startTime`, `endTime`, and client-provided `distanceKm` fields are intentionally
removed from the contract.

### Trucks and assignments (JWT required)

Truck list/get operations are available to authenticated drivers and admins:

- `GET /api/trucks`
  - Returns active trucks for drivers and admins.
  - Admins may use `?includeRetired=true` to include retired trucks. Drivers receive `403` for
    that query.
- `GET /api/trucks/{id}`
  - Returns an active truck to a driver; admins may also retrieve retired trucks.
- `GET /api/trucks/me`
  - Returns the authenticated driver's active current truck, or `404` when unassigned.
  - `GET /api/trucks/my-assignment` and `GET /api/drivers/me/truck` are equivalent aliases.

Only admins may change truck data:

- `POST /api/trucks` with `{ "registrationNumber": "TRUCK-001", "make": "Volvo", "model": "FH" }`.
- `PUT /api/trucks/{id}` with the same fields and optional `isActive` to restore/retire.
- `POST /api/trucks/{id}/retire` soft-retires a truck and clears its current assignment.
- `DELETE /api/trucks/{id}` is a soft-retire alias that returns `204`.
- `PUT /api/trucks/assignments/{driverId}` with `{ "truckId": "<truck-guid>" }` assigns a truck;
  `{ "truckId": null }` clears it. `DELETE /api/trucks/assignments/{driverId}` also clears it.
- `PUT /api/trucks/{truckId}/assignment` with `{ "driverId": "<driver-id>" }` and
  `DELETE /api/trucks/{truckId}/assignment` are equivalent truck-oriented assignment routes.

Truck responses are raw JSON objects (not wrapped) with this shape:

```json
{
  "id": "c4b8f4a4-0b12-4e87-96d7-6f0f1b7c4d6a",
  "registrationNumber": "TRUCK-001",
  "make": "Volvo",
  "model": "FH",
  "isActive": true,
  "retiredAtUtc": null,
  "assignedDriverId": "identity-user-id",
  "assignedDriverName": "Driver Name",
  "createdAtUtc": "2026-09-26T07:30:00Z",
  "updatedAtUtc": "2026-09-26T07:30:00Z"
}
```

Registration numbers are trimmed and normalized to uppercase before uniqueness checks. A truck
can have at most one current driver, and assigning a truck replaces any current assignment on
both the driver and truck sides. Retired trucks cannot be assigned or selected for new trips.

## Frontend integration

The frontend should send an `Authorization` header with the JWT bearer token after login and consume this login shape:

```json
{
  "token": "...",
  "user": {
    "id": "...",
    "email": "driver@example.com",
    "name": "Driver Name",
    "role": "Driver"
  }
}
```

## Test

```bash
dotnet test TruckDriverTrips.slnx
```
