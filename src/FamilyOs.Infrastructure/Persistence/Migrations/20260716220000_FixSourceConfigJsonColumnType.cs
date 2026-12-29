using Microsoft.EntityFrameworkCore.Migrations;
using FamilyOs.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FamilyOs.Infrastructure.Persistence.Migrations;

/// <summary>
/// app.source.config_json was mistakenly typed "jsonb", but every write path
/// (ConnectGmailCommandHandler, GmailIngestionService) stores an ENCRYPTED blob there
/// (ISourceConfigProtector.Protect — ASP.NET Core Data Protection, a base64 ciphertext),
/// never raw JSON — so Postgres rejects every real write with "22P02: invalid input
/// syntax for type json" the moment actual encryption is used (a unit test mocking the
/// protector never exercises the real column type). Fixes the Gmail-connect 500.
///
/// Hand-written (like 20260712000001_RelaxReminderAnchorConstraint) rather than scaffolded
/// via `dotnet ef migrations add`: FamilyOsDbContextModelSnapshot.cs is badly out of date
/// (it only knows about 5 of the ~30 tables in app.__ef_migrations_history) and running the
/// scaffolder against it would generate a migration that drops/recreates most of the schema.
/// That snapshot desync is a separate, pre-existing issue — flagged, not fixed here.
/// </summary>
[DbContext(typeof(FamilyOsDbContext))]
[Migration("20260716220000_FixSourceConfigJsonColumnType")]
public partial class FixSourceConfigJsonColumnType : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
            ALTER TABLE app.source ALTER COLUMN config_json TYPE text;
            ALTER TABLE app.source ALTER COLUMN config_json SET DEFAULT '{}'::text;
        ");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // NOTE: will FAIL if any config_json value isn't valid JSON syntax — which, per the
        // bug this migration fixes, is true for every row written since Gmail connect went
        // live (they're all encrypted, non-JSON blobs). Rolling back only makes sense on a
        // database where no Gmail source was ever successfully connected.
        migrationBuilder.Sql("ALTER TABLE app.source ALTER COLUMN config_json TYPE jsonb USING config_json::jsonb;");
    }
}
