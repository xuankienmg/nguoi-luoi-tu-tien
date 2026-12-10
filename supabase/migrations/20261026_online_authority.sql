DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'game') THEN
        CREATE SCHEMA game;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS game."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'game') THEN
            CREATE SCHEMA game;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE TABLE game."OnlineRequests" (
        "OwnerId" uuid NOT NULL,
        "RequestId" uuid NOT NULL,
        "Fingerprint" character varying(64) NOT NULL,
        "Response" text NOT NULL,
        "Status" integer NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_OnlineRequests" PRIMARY KEY ("OwnerId", "RequestId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE TABLE game."Players" (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "LastChannelAt" timestamp with time zone NOT NULL,
        "Name" character varying(64) NOT NULL,
        "StarterChosen" boolean NOT NULL,
        "Realm" integer NOT NULL,
        "Stage" integer NOT NULL,
        "Qi" double precision NOT NULL,
        "Bonus" double precision NOT NULL,
        "PillBonus" double precision NOT NULL,
        "Skin" text NOT NULL,
        "Gender" text NOT NULL,
        "SkinsUnlocked" text NOT NULL,
        "AutoExplore" boolean NOT NULL,
        "ExploreReadyAt" timestamp with time zone NOT NULL,
        "LastTickAt" timestamp with time zone NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "Area" integer NOT NULL,
        "AreaMax" integer NOT NULL,
        "Chapter" integer NOT NULL,
        "ChapterMax" integer NOT NULL,
        "MapVer" integer NOT NULL,
        "Diff" integer NOT NULL,
        "DiffProg" text NOT NULL,
        "Cleared" text NOT NULL,
        "MapRealm" integer NOT NULL,
        "BreakCooldownUntil" timestamp with time zone NOT NULL,
        "DebuffUntil" timestamp with time zone NOT NULL,
        "Skills" text NOT NULL,
        "LearnedManuals" text NOT NULL,
        "ManualVersion" integer NOT NULL,
        "ManualProgress" text NOT NULL,
        "ActiveManual" text NOT NULL,
        "BossKills" integer NOT NULL,
        "ElixirPoints" integer NOT NULL,
        "SkillSlots" text NOT NULL,
        "Admin" text NOT NULL,
        "AdminPoints" integer NOT NULL,
        "Redeemed" text NOT NULL,
        "SpinHistory" text NOT NULL,
        "SpinDay" text NOT NULL,
        "SpinDailyUsed" integer NOT NULL,
        "PetSpinDay" text NOT NULL,
        "PetSpinDailyUsed" integer NOT NULL,
        "SpinPityUsed" integer NOT NULL,
        "PetSpinPityUsed" integer NOT NULL,
        "EventKey" text NOT NULL,
        "EventPoints" integer NOT NULL,
        "EventClaimed" text NOT NULL,
        "LbSecret" text NOT NULL,
        "Tainted" boolean NOT NULL,
        "Flagged" boolean NOT NULL,
        "AlchemyExp" integer NOT NULL,
        "RefineRecipe" integer NOT NULL,
        "RefineStartAt" timestamp with time zone NOT NULL,
        "RefineEndAt" timestamp with time zone NOT NULL,
        "RefineLeft" integer NOT NULL,
        "RefineCatalyst" boolean NOT NULL,
        "LastRefine" text NOT NULL,
        "LastRefineAt" timestamp with time zone NOT NULL,
        "BodyHp" bigint NOT NULL,
        "BodyDef" bigint NOT NULL,
        "Hatch" text NOT NULL,
        "GemVault" text NOT NULL,
        "GemSlots" text NOT NULL,
        CONSTRAINT "PK_Players" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE TABLE game."Equipment" (
        "PlayerId" uuid NOT NULL,
        "Slot" character varying(20) NOT NULL,
        "ItemId" character varying(40) NOT NULL,
        CONSTRAINT "PK_Equipment" PRIMARY KEY ("PlayerId", "Slot"),
        CONSTRAINT "FK_Equipment_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE TABLE game."Inventory" (
        "PlayerId" uuid NOT NULL,
        "ItemId" character varying(40) NOT NULL,
        "Count" integer NOT NULL,
        CONSTRAINT "PK_Inventory" PRIMARY KEY ("PlayerId", "ItemId"),
        CONSTRAINT "FK_Inventory_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE TABLE game."Logs" (
        "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
        "PlayerId" uuid NOT NULL,
        "At" timestamp with time zone NOT NULL,
        "Text" character varying(500) NOT NULL,
        "Kind" character varying(10) NOT NULL,
        CONSTRAINT "PK_Logs" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Logs_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE TABLE game."Pets" (
        "Id" uuid NOT NULL,
        "PlayerId" uuid NOT NULL,
        "DefId" text NOT NULL,
        "Level" integer NOT NULL,
        "Exp" integer NOT NULL,
        "Form" integer NOT NULL,
        "AppearanceForm" integer NOT NULL,
        "Quality" integer NOT NULL,
        "Stars" integer NOT NULL,
        "StarPts" integer NOT NULL,
        "AptAtk" integer NOT NULL,
        "AptDef" integer NOT NULL,
        "AptHp" integer NOT NULL,
        "Slot" integer NOT NULL,
        "FoodSpent" integer NOT NULL,
        "Awaken" integer NOT NULL,
        "GearCollar" text NOT NULL,
        "GearArmor" text NOT NULL,
        "GearCharm" text NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Pets" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Pets_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE INDEX "IX_Logs_PlayerId_Id" ON game."Logs" ("PlayerId", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE INDEX "IX_OnlineRequests_OwnerId_CreatedAt" ON game."OnlineRequests" ("OwnerId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE INDEX "IX_Pets_PlayerId" ON game."Pets" ("PlayerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    CREATE UNIQUE INDEX "IX_Players_OwnerId" ON game."Players" ("OwnerId") WHERE "OwnerId" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    DO $$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname='game_backend') THEN CREATE ROLE game_backend NOLOGIN; END IF; END $$;
    ALTER TABLE game."Players" ADD CONSTRAINT players_auth_owner_fk FOREIGN KEY ("OwnerId") REFERENCES auth.users(id) ON DELETE CASCADE;
    ALTER TABLE game."OnlineRequests" ADD CONSTRAINT requests_auth_owner_fk FOREIGN KEY ("OwnerId") REFERENCES auth.users(id) ON DELETE CASCADE;
    REVOKE ALL ON SCHEMA game FROM PUBLIC, anon, authenticated;
    REVOKE ALL ON ALL TABLES IN SCHEMA game FROM PUBLIC, anon, authenticated;
    REVOKE ALL ON ALL SEQUENCES IN SCHEMA game FROM PUBLIC, anon, authenticated;
    ALTER DEFAULT PRIVILEGES IN SCHEMA game REVOKE ALL ON TABLES FROM PUBLIC, anon, authenticated;
    GRANT USAGE ON SCHEMA game TO game_backend;GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030042413_OnlineBaseline') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261030042413_OnlineBaseline', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030101521_OnlineLeaderboard') THEN
    CREATE TABLE game."LeaderboardEntries" (
        "PlayerId" uuid NOT NULL,
        "Name" character varying(64) NOT NULL,
        "Realm" integer NOT NULL,
        "Stage" integer NOT NULL,
        "Level" integer NOT NULL,
        "Qi" double precision NOT NULL,
        "RealmName" character varying(64) NOT NULL,
        "StageName" character varying(64) NOT NULL,
        "Power" bigint NOT NULL,
        "Progress" bigint NOT NULL,
        "PetPower" bigint NOT NULL,
        "Equipment" text NOT NULL,
        "Stats" text NOT NULL,
        "Flagged" boolean NOT NULL,
        "Key" text NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_LeaderboardEntries" PRIMARY KEY ("PlayerId"),
        CONSTRAINT "FK_LeaderboardEntries_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030101521_OnlineLeaderboard') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030101521_OnlineLeaderboard') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261030101521_OnlineLeaderboard', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103203_OnlineMarket') THEN
    CREATE TABLE game."MarketListings" (
        "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
        "SellerId" uuid NOT NULL,
        "SellerName" character varying(64) NOT NULL,
        "ItemId" character varying(40) NOT NULL,
        "Qty" integer NOT NULL,
        "Price" bigint NOT NULL,
        "Status" character varying(10) NOT NULL,
        "BuyerId" uuid,
        "BuyerName" character varying(64),
        "Payout" bigint NOT NULL,
        "SellerClaimed" boolean NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "ClosedAt" timestamp with time zone,
        CONSTRAINT "PK_MarketListings" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MarketListings_Players_SellerId" FOREIGN KEY ("SellerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103203_OnlineMarket') THEN
    CREATE INDEX "IX_MarketListings_BuyerId_ClosedAt" ON game."MarketListings" ("BuyerId", "ClosedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103203_OnlineMarket') THEN
    CREATE INDEX "IX_MarketListings_SellerId_Status" ON game."MarketListings" ("SellerId", "Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103203_OnlineMarket') THEN
    CREATE INDEX "IX_MarketListings_Status_CreatedAt" ON game."MarketListings" ("Status", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103203_OnlineMarket') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103203_OnlineMarket') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261030103203_OnlineMarket', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    ALTER TABLE game."LeaderboardEntries" ADD "Loadout" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    CREATE TABLE game."ArenaFights" (
        "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
        "AttackerId" uuid NOT NULL,
        "DefenderId" uuid NOT NULL,
        "AttackerName" character varying(64) NOT NULL,
        "DefenderName" character varying(64) NOT NULL,
        "Win" boolean NOT NULL,
        "AttackerRank" bigint NOT NULL,
        "DefenderRank" bigint NOT NULL,
        "Swapped" boolean NOT NULL,
        "Seed" bigint NOT NULL,
        "Status" character varying(10) NOT NULL,
        "Practice" boolean NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ArenaFights" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    CREATE TABLE game."ArenaRanks" (
        "PlayerId" uuid NOT NULL,
        "Pos" bigint NOT NULL,
        "Wins" integer NOT NULL,
        "Losses" integer NOT NULL,
        "JoinedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ArenaRanks" PRIMARY KEY ("PlayerId"),
        CONSTRAINT "FK_ArenaRanks_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    CREATE INDEX "IX_ArenaFights_AttackerId_CreatedAt" ON game."ArenaFights" ("AttackerId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    CREATE INDEX "IX_ArenaFights_DefenderId_CreatedAt" ON game."ArenaFights" ("DefenderId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    CREATE UNIQUE INDEX "IX_ArenaRanks_Pos" ON game."ArenaRanks" ("Pos");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261030103938_OnlineArena') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261030103938_OnlineArena', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."Players" ALTER COLUMN "Qi" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."Players" ALTER COLUMN "BodyHp" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."Players" ALTER COLUMN "BodyDef" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."LeaderboardEntries" ALTER COLUMN "Qi" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."LeaderboardEntries" ALTER COLUMN "Power" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."LeaderboardEntries" ALTER COLUMN "PetPower" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    ALTER TABLE game."Inventory" ALTER COLUMN "Count" TYPE numeric;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102061934_OnlineDecimalNumbers') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261102061934_OnlineDecimalNumbers', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102102558_OnlineShopDaily') THEN
    ALTER TABLE game."Players" ADD "ShopBought" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102102558_OnlineShopDaily') THEN
    ALTER TABLE game."Players" ADD "ShopDay" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261102102558_OnlineShopDaily') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261102102558_OnlineShopDaily', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103032207_OnlineKyDuyen') THEN
    ALTER TABLE game."Players" ADD "DaoTam" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103032207_OnlineKyDuyen') THEN
    ALTER TABLE game."Players" ADD "KyDuyenKey" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103032207_OnlineKyDuyen') THEN
    ALTER TABLE game."Players" ADD "ThienThu" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103032207_OnlineKyDuyen') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261103032207_OnlineKyDuyen', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103072301_OnlineDonateVip') THEN
    ALTER TABLE game."Players" ADD "Speed2" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103072301_OnlineDonateVip') THEN
    ALTER TABLE game."Players" ADD "Speed2On" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103072301_OnlineDonateVip') THEN
    CREATE TABLE game."DonateCodes" (
        "Code" character varying(20) NOT NULL,
        "Amount" integer NOT NULL,
        "Vnd" bigint NOT NULL,
        "Note" character varying(100) NOT NULL,
        "CreatedBy" uuid NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UsedAt" timestamp with time zone,
        "UsedByPlayer" uuid,
        "UsedByOwner" uuid,
        "Offline" boolean NOT NULL,
        CONSTRAINT "PK_DonateCodes" PRIMARY KEY ("Code")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103072301_OnlineDonateVip') THEN
    CREATE INDEX "IX_DonateCodes_CreatedAt" ON game."DonateCodes" ("CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103072301_OnlineDonateVip') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261103072301_OnlineDonateVip') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261103072301_OnlineDonateVip', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261104043055_OnlinePlayerXmin') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261104043055_OnlinePlayerXmin', '8.0.11');
    END IF;
END $EF$;
COMMIT;


START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261104132011_OnlineDailyLogin') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "LoginDay" text NOT NULL DEFAULT '';
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "LoginStep" integer NOT NULL DEFAULT 0;
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261104132011_OnlineDailyLogin', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261105040000_OnlineMarketCurrency') THEN
    ALTER TABLE game."MarketListings" ADD COLUMN IF NOT EXISTS "Currency" character varying(40) NOT NULL DEFAULT 'linh_thach';
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261105040000_OnlineMarketCurrency', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261107140631_OnlineChat') THEN
    CREATE TABLE game."ChatMessages" (
        "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
        "At" timestamp with time zone NOT NULL,
        "Kind" character varying(10) NOT NULL,
        "PlayerId" uuid,
        "Name" character varying(64) NOT NULL,
        "Realm" integer NOT NULL,
        "Text" character varying(300) NOT NULL,
        CONSTRAINT "PK_ChatMessages" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ChatMessages_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261107140631_OnlineChat') THEN
    CREATE INDEX "IX_ChatMessages_At" ON game."ChatMessages" ("At");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261107140631_OnlineChat') THEN
    CREATE INDEX "IX_ChatMessages_PlayerId_At" ON game."ChatMessages" ("PlayerId", "At");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261107140631_OnlineChat') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261107140631_OnlineChat') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261107140631_OnlineChat', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261108061001_OnlineNewbieQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "NewbieQuestCount" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261108061001_OnlineNewbieQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "NewbieQuestStep" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261108061001_OnlineNewbieQuest') THEN
    UPDATE game."Players" SET "NewbieQuestStep" = 14 WHERE "Realm" >= 1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261108061001_OnlineNewbieQuest') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261108061001_OnlineNewbieQuest', '8.0.11');
    END IF;
END $EF$;
DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113031735_OnlineSwarmReward') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "SwarmClaims" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113031735_OnlineSwarmReward') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "SwarmDay" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113031735_OnlineSwarmReward') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "SwarmEntries" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113031735_OnlineSwarmReward') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261113031735_OnlineSwarmReward', '8.0.11');
    END IF;
END $EF$;

COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261110090000_OnlinePetRealm') THEN
    ALTER TABLE game."Pets" ADD COLUMN IF NOT EXISTS "Realm" integer NOT NULL DEFAULT -1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261110090000_OnlinePetRealm') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261110090000_OnlinePetRealm', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DqDay" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DqCounts" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DqWeek" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DqClaimed" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DqWeekPoints" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DqWeekClaimed" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111090000_OnlineDailyQuest') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261111090000_OnlineDailyQuest', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE TABLE game."Sects" (
        "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
        "Name" character varying(32) NOT NULL,
        "NameKey" character varying(32) NOT NULL,
        "Level" integer NOT NULL,
        "Fund" bigint NOT NULL,
        "Notice" character varying(120) NOT NULL,
        "AutoAccept" boolean NOT NULL,
        "MinRealm" integer NOT NULL,
        "LeaderId" uuid NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Sects" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE UNIQUE INDEX "IX_Sects_NameKey" ON game."Sects" ("NameKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE TABLE game."SectMembers" (
        "PlayerId" uuid NOT NULL,
        "SectId" bigint,
        "Role" character varying(10) NOT NULL,
        "Contribution" bigint NOT NULL,
        "TotalContribution" bigint NOT NULL,
        "JoinedAt" timestamp with time zone NOT NULL,
        "LeftAt" timestamp with time zone,
        "CheckinDay" character varying(10) NOT NULL,
        "DonateDay" character varying(10) NOT NULL,
        "DonateCount" integer NOT NULL,
        "ShopWeek" character varying(10) NOT NULL,
        "ShopBought" character varying(400) NOT NULL,
        CONSTRAINT "PK_SectMembers" PRIMARY KEY ("PlayerId"),
        CONSTRAINT "FK_SectMembers_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_SectMembers_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES game."Sects" ("Id") ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE INDEX "IX_SectMembers_SectId" ON game."SectMembers" ("SectId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE TABLE game."SectApplications" (
        "Id" bigint GENERATED BY DEFAULT AS IDENTITY,
        "SectId" bigint NOT NULL,
        "PlayerId" uuid NOT NULL,
        "At" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_SectApplications" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_SectApplications_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_SectApplications_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES game."Sects" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE INDEX "IX_SectApplications_PlayerId" ON game."SectApplications" ("PlayerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE UNIQUE INDEX "IX_SectApplications_SectId_PlayerId" ON game."SectApplications" ("SectId", "PlayerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    ALTER TABLE game."ChatMessages" ADD COLUMN IF NOT EXISTS "SectId" bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    CREATE INDEX "IX_ChatMessages_SectId_Id" ON game."ChatMessages" ("SectId", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    ALTER TABLE game."ChatMessages" ADD CONSTRAINT "FK_ChatMessages_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES game."Sects" ("Id") ON DELETE CASCADE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111100000_OnlineSect') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261111100000_OnlineSect', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    ALTER TABLE game."Sects" ADD "BuffDay" character varying(10) NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    ALTER TABLE game."SectMembers" ADD "BossRef" double precision NOT NULL DEFAULT 0.0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    CREATE TABLE game."SectBosses" (
        "SectId" bigint NOT NULL,
        "Day" character varying(10) NOT NULL,
        "BossId" character varying(40) NOT NULL,
        "MaxHp" double precision NOT NULL,
        "Damage" double precision NOT NULL,
        "DefeatedAt" timestamp with time zone,
        CONSTRAINT "PK_SectBosses" PRIMARY KEY ("SectId", "Day"),
        CONSTRAINT "FK_SectBosses_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES game."Sects" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    CREATE TABLE game."SectBossHits" (
        "SectId" bigint NOT NULL,
        "Day" character varying(10) NOT NULL,
        "PlayerId" uuid NOT NULL,
        "Hits" integer NOT NULL,
        "Damage" double precision NOT NULL,
        "ChestClaimed" boolean NOT NULL,
        CONSTRAINT "PK_SectBossHits" PRIMARY KEY ("SectId", "Day", "PlayerId"),
        CONSTRAINT "FK_SectBossHits_Players_PlayerId" FOREIGN KEY ("PlayerId") REFERENCES game."Players" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_SectBossHits_Sects_SectId" FOREIGN KEY ("SectId") REFERENCES game."Sects" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    CREATE INDEX "IX_SectBossHits_PlayerId" ON game."SectBossHits" ("PlayerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA game TO game_backend;
    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA game TO game_backend;
    DO $$ DECLARE t record; BEGIN FOR t IN SELECT tablename FROM pg_tables WHERE schemaname='game' LOOP
      EXECUTE format('ALTER TABLE game.%I ENABLE ROW LEVEL SECURITY',t.tablename);
      EXECUTE format('DROP POLICY IF EXISTS backend_only ON game.%I',t.tablename);
      EXECUTE format('CREATE POLICY backend_only ON game.%I TO game_backend USING (true) WITH CHECK (true)',t.tablename);
    END LOOP; END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261111110000_OnlineSectBoss') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261111110000_OnlineSectBoss', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261112090000_OnlineArenaTier') THEN
    ALTER TABLE game."ArenaRanks" ADD COLUMN IF NOT EXISTS "Points" integer NOT NULL DEFAULT 0;
    ALTER TABLE game."ArenaRanks" ADD COLUMN IF NOT EXISTS "Protect" integer NOT NULL DEFAULT 0;
    ALTER TABLE game."ArenaRanks" ADD COLUMN IF NOT EXISTS "DailyClaimDay" text NOT NULL DEFAULT '';
    ALTER TABLE game."ArenaRanks" ADD COLUMN IF NOT EXISTS "WeeklyClaimWeek" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261112090000_OnlineArenaTier') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261112090000_OnlineArenaTier', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113075127_OnlineVipStoneExchange') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "VipStoneCount" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113075127_OnlineVipStoneExchange') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "VipStoneDay" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113075127_OnlineVipStoneExchange') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261113075127_OnlineVipStoneExchange', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113082942_OnlineForge') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "ForgeLevels" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113082942_OnlineForge') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "ForgeState" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261113082942_OnlineForge') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261113082942_OnlineForge', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261114090000_OnlineBiCanh') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "BiCanhState" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261114090000_OnlineBiCanh') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261114090000_OnlineBiCanh', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261124120000_OnlinePermanentPills') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "PermanentPills" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261124120000_OnlinePermanentPills') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261124120000_OnlinePermanentPills', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261202120000_OnlineDongPhu') THEN
    ALTER TABLE game."Players" ADD COLUMN IF NOT EXISTS "DongPhuState" text NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM game."__EFMigrationsHistory" WHERE "MigrationId" = '20261202120000_OnlineDongPhu') THEN
    INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261202120000_OnlineDongPhu', '8.0.11');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;
ALTER TABLE game."Players"
    ADD COLUMN IF NOT EXISTS "Christmas2026Earned" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "Christmas2026Hung" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "Christmas2026Claimed" integer NOT NULL DEFAULT 0;
INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261209120000_OnlineChristmas2026', '8.0.11')
ON CONFLICT ("MigrationId") DO NOTHING;
COMMIT;

START TRANSACTION;
ALTER TABLE game."Players"
    ADD COLUMN IF NOT EXISTS "Christmas2026DailyEarned" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "Christmas2026DailyHung" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "Christmas2026DailyClaimed" integer NOT NULL DEFAULT 0;
INSERT INTO game."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261210120000_OnlineChristmasDailyReset', '8.0.11')
ON CONFLICT ("MigrationId") DO NOTHING;
COMMIT;
