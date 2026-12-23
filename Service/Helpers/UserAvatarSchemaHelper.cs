using Microsoft.EntityFrameworkCore;
using Postgres;

namespace Service.Helpers;

/// <summary>
/// <c>user_avatar</c> tablosunu kurar (22 Ara 2026); süreç başına bir kez
/// (<see cref="UserQuestClaimSchemaHelper"/> kalıbı). Tabloyu okuyan her yol
/// önce bunu çağırır.
/// </summary>
public static class UserAvatarSchemaHelper
{
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);
    private static bool _isReady;

    public static async Task EnsureCreatedAsync(
        StelindaContext context,
        CancellationToken cancellationToken)
    {
        if (_isReady) return;

        await SchemaLock.WaitAsync(cancellationToken);
        try
        {
            if (_isReady) return;

            await context.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE IF NOT EXISTS user_avatar (
                    user_id text PRIMARY KEY REFERENCES "AspNetUsers"("Id") ON DELETE CASCADE,
                    premium_avatar text NOT NULL,
                    updated_at timestamp with time zone NOT NULL
                );
                """,
                cancellationToken);

            _isReady = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }
}
