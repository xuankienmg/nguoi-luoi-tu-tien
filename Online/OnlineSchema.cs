using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace VanDao.Online;

/// <summary>Online schema settings shared by the backend, `dotnet ef` and the local tools.</summary>
public static class OnlineSchema
{
    public static void Npgsql(NpgsqlDbContextOptionsBuilder o) => o.MigrationsHistoryTable("__EFMigrationsHistory", "game");

    /// <summary>12/2026: đo trên máy chủ thật, mở kết nối mới tới Supabase mất ~500 ms (TLS + xác thực) mỗi khi pool đã đóng
    /// kết nối rảnh (mặc định sau 300 giây, Minimum Pool Size = 0). Giữ sẵn vài kết nối và gửi keepalive để NAT / pooler
    /// không cắt. Connection string đã tự đặt các khóa này thì giữ nguyên.</summary>
    public const int WarmConnections = 3, KeepaliveSeconds = 30;

    public static string? WarmPool(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return connectionString;
        var b = new global::Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        if (!Has(connectionString, "Minimum Pool Size", "MinPoolSize", "Min Pool Size")) b.MinPoolSize = WarmConnections;
        if (!Has(connectionString, "Keepalive")) b.KeepAlive = KeepaliveSeconds;
        return b.ConnectionString;
    }

    private static bool Has(string cs, params string[] keys) =>
        cs.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)[0].Trim())
            .Any(k => keys.Any(x => x.Equals(k, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Only game_backend may touch schema game; Supabase anon/authenticated roles are locked out.</summary>
    public const string Security = """
        DO $$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname='game_backend') THEN CREATE ROLE game_backend NOLOGIN; END IF; END $$;
        ALTER TABLE game."Players" ADD CONSTRAINT players_auth_owner_fk FOREIGN KEY ("OwnerId") REFERENCES auth.users(id) ON DELETE CASCADE;
        ALTER TABLE game."OnlineRequests" ADD CONSTRAINT requests_auth_owner_fk FOREIGN KEY ("OwnerId") REFERENCES auth.users(id) ON DELETE CASCADE;
        REVOKE ALL ON SCHEMA game FROM PUBLIC, anon, authenticated;
        REVOKE ALL ON ALL TABLES IN SCHEMA game FROM PUBLIC, anon, authenticated;
        REVOKE ALL ON ALL SEQUENCES IN SCHEMA game FROM PUBLIC, anon, authenticated;
        ALTER DEFAULT PRIVILEGES IN SCHEMA game REVOKE ALL ON TABLES FROM PUBLIC, anon, authenticated;
        GRANT USAGE ON SCHEMA game TO game_backend;
        """ + Grants;

    /// <summary>Re-run after every migration so tables added later get the same grants and RLS.</summary>
    public const string Grants = """
        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
        GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
        DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
          EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
          EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
          EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
        END LOOP; END $$;
        """;
}
