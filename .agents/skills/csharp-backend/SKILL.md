---
name: csharp-backend
description: C#/.NET backend fejlesztési szabványok a factoryban. Mindig használd, ha .NET/C# kódot írsz, módosítasz vagy reviewolsz - API, EF Core, tesztek, projektszerkezet.
---
# C# Backend szabványok
## Projektszerkezet
src/<Termek>.Api | .Application | .Domain | .Infrastructure; tests/<Termek>.UnitTests | .IntegrationTests
## Szabályok
- Minimal API vagy Controller — projektenként EGY stílus, az architect dönti el
- DTO-k rekordként; Domain entitás soha nem megy ki az API-n
- Validáció: FluentValidation; hibák: ProblemDetails (RFC 9457)
- EF Core: DbContext az Infrastructure-ben, `AsNoTracking` olvasásnál,
  N+1 tilos (Include vagy projekció), migráció: `dotnet ef migrations add <Timestamp>_<Feature>_<Leiras>`
- Konfig: IOptions<T> + env-változók; connection string SOHA nem hardcode
- Logging: ILogger strukturált paraméterekkel; Serilog ha kell sink
- Auth: ASP.NET Identity / JWT bearer a kontrakt szerint
## Tesztek
- xUnit + FluentAssertions; use case-enként happy path + legalább 1 hibaág
- Integrációs teszt: Testcontainers-szel valódi PostgreSQL ellen
## Kész-definíció
`dotnet build -warnaserror` és `dotnet test` zöld, OpenAPI generálódik és egyezik a kontrakttal.
