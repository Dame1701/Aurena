using Aurena.Core.Models;
using Aurena.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aurena.Tests.Services;

public sealed class SourceIdConverterDiagnostic
{
    [Fact]
    public void Dump()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(conn).Options);

        var entity = ctx.Model.FindEntityType(typeof(TrackRating))!;
        var source = entity.FindProperty("SourceId")!;
        var track = entity.FindProperty("TrackId")!;

        throw new Xunit.Sdk.XunitException(
            $"SourceId: clr={source.ClrType.Name} conv={source.GetValueConverter()?.GetType().Name ?? "NULL"} " +
            $"mapping={source.FindTypeMapping()?.GetType().Name ?? "NULL"} | " +
            $"TrackId: clr={track.ClrType.Name} conv={track.GetValueConverter()?.GetType().Name ?? "NULL"} " +
            $"mapping={track.FindTypeMapping()?.GetType().Name ?? "NULL"}");
    }
}
