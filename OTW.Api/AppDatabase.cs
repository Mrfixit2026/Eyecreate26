using System.Data.Common;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace OTW.Api;

public sealed class AppDatabase
{
    private readonly string _provider;
    private readonly string _connectionString;

    public AppDatabase(string provider, string connectionString)
    {
        _provider = provider;
        _connectionString = connectionString;
    }

    public void Initialize()
    {
        using var connection = OpenConnection();
        using (var schema = connection.CreateCommand())
        {
            schema.CommandText = """
                CREATE TABLE IF NOT EXISTS schema_version (
                    id INTEGER PRIMARY KEY CHECK (id = 1),
                    version INTEGER NOT NULL
                );
                INSERT INTO schema_version (id, version)
                VALUES (1, 1)
                ON CONFLICT (id) DO NOTHING;
                CREATE TABLE IF NOT EXISTS organizations (
                    id TEXT PRIMARY KEY,
                    name TEXT NOT NULL,
                    created_utc TEXT NOT NULL
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ux_organizations_name
                    ON organizations (lower(name));
                CREATE TABLE IF NOT EXISTS users (
                    id TEXT PRIMARY KEY,
                    email TEXT NOT NULL UNIQUE,
                    display_name TEXT NOT NULL,
                    password_hash TEXT NOT NULL,
                    is_platform_admin INTEGER NOT NULL CHECK (is_platform_admin IN (0, 1)),
                    created_utc TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS memberships (
                    user_id TEXT PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
                    organization_id TEXT NOT NULL REFERENCES organizations(id) ON DELETE CASCADE,
                    role TEXT NOT NULL CHECK (role IN ('DistrictAdmin', 'SchoolStaff', 'Driver', 'Guardian'))
                );
                CREATE INDEX IF NOT EXISTS ix_memberships_organization_id
                    ON memberships(organization_id);
                CREATE TABLE IF NOT EXISTS schools (
                    id TEXT PRIMARY KEY,
                    organization_id TEXT NOT NULL REFERENCES organizations(id) ON DELETE CASCADE,
                    name TEXT NOT NULL,
                    created_utc TEXT NOT NULL
                );
                CREATE UNIQUE INDEX IF NOT EXISTS ux_schools_organization_name
                    ON schools (organization_id, lower(name));
                CREATE TABLE IF NOT EXISTS data_protection_keys (
                    id TEXT PRIMARY KEY,
                    friendly_name TEXT,
                    element_xml TEXT NOT NULL,
                    created_utc TEXT NOT NULL
                );
                """;
            schema.ExecuteNonQuery();
        }

        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "SELECT version FROM schema_version WHERE id = 1;";
        var schemaVersion = Convert.ToInt32(versionCommand.ExecuteScalar());
        if (schemaVersion > 1)
        {
            throw new InvalidOperationException(
                $"Database schema version {schemaVersion} is newer than this API supports.");
        }
    }

    public bool IsHealthy()
    {
        try
        {
            using var connection = OpenConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1;";
            return Convert.ToInt32(command.ExecuteScalar()) == 1;
        }
        catch (DbException)
        {
            return false;
        }
    }

    public bool IsUniqueViolation(DbException exception) =>
        exception switch
        {
            SqliteException sqlite => sqlite.SqliteErrorCode == SqliteErrorCodes.Constraint,
            PostgresException postgres => postgres.SqlState == "23505",
            _ => false
        };

    public bool TryCreatePlatformAdmin(string name, string email, string passwordHash)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        if (_provider == "postgres")
        {
            using var adminLock = connection.CreateCommand();
            adminLock.Transaction = transaction;
            adminLock.CommandText = "SELECT pg_advisory_xact_lock(78119001);";
            adminLock.ExecuteNonQuery();
        }

        using (var count = connection.CreateCommand())
        {
            count.Transaction = transaction;
            count.CommandText = "SELECT COUNT(*) FROM users;";
            if (Convert.ToInt32(count.ExecuteScalar()) != 0)
            {
                transaction.Rollback();
                return false;
            }
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO users (id, email, display_name, password_hash, is_platform_admin, created_utc)
                VALUES (@id, @email, @name, @password_hash, 1, @created_utc);
                """;
            AddParameter(insert, "@id", NewId());
            AddParameter(insert, "@email", email);
            AddParameter(insert, "@name", name);
            AddParameter(insert, "@password_hash", passwordHash);
            AddParameter(insert, "@created_utc", UtcNow());
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
        return true;
    }

    public AccountInfo? FindAccount(string email)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT users.id, users.email, users.display_name, users.password_hash,
                   users.is_platform_admin, memberships.organization_id, memberships.role
            FROM users
            LEFT JOIN memberships ON memberships.user_id = users.id
            WHERE users.email = @email;
            """;
        AddParameter(command, "@email", email);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var isPlatformAdmin = Convert.ToInt64(reader.GetValue(4)) == 1;
        if (!isPlatformAdmin && reader.IsDBNull(5))
        {
            return null;
        }

        return new AccountInfo(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            isPlatformAdmin ? "PlatformAdmin" : reader.GetString(6),
            reader.IsDBNull(5) ? null : reader.GetString(5));
    }

    public OrganizationSummary CreateOrganization(
        string name,
        string administratorName,
        string administratorEmail,
        string administratorPasswordHash)
    {
        var organization = new OrganizationSummary(NewId(), name, UtcNow());
        var userId = NewId();
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        using (var insertOrganization = connection.CreateCommand())
        {
            insertOrganization.Transaction = transaction;
            insertOrganization.CommandText = """
                INSERT INTO organizations (id, name, created_utc)
                VALUES (@id, @name, @created_utc);
                """;
            AddParameter(insertOrganization, "@id", organization.Id);
            AddParameter(insertOrganization, "@name", organization.Name);
            AddParameter(insertOrganization, "@created_utc", organization.CreatedUtc);
            insertOrganization.ExecuteNonQuery();
        }

        using (var insertUser = connection.CreateCommand())
        {
            insertUser.Transaction = transaction;
            insertUser.CommandText = """
                INSERT INTO users (id, email, display_name, password_hash, is_platform_admin, created_utc)
                VALUES (@id, @email, @name, @password_hash, 0, @created_utc);
                """;
            AddParameter(insertUser, "@id", userId);
            AddParameter(insertUser, "@email", administratorEmail);
            AddParameter(insertUser, "@name", administratorName);
            AddParameter(insertUser, "@password_hash", administratorPasswordHash);
            AddParameter(insertUser, "@created_utc", organization.CreatedUtc);
            insertUser.ExecuteNonQuery();
        }

        using (var insertMembership = connection.CreateCommand())
        {
            insertMembership.Transaction = transaction;
            insertMembership.CommandText = """
                INSERT INTO memberships (user_id, organization_id, role)
                VALUES (@user_id, @organization_id, 'DistrictAdmin');
                """;
            AddParameter(insertMembership, "@user_id", userId);
            AddParameter(insertMembership, "@organization_id", organization.Id);
            insertMembership.ExecuteNonQuery();
        }

        transaction.Commit();
        return organization;
    }

    public OrganizationSummary? FindOrganization(string organizationId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, created_utc
            FROM organizations
            WHERE id = @organization_id;
            """;
        AddParameter(command, "@organization_id", organizationId);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new OrganizationSummary(reader.GetString(0), reader.GetString(1), reader.GetString(2))
            : null;
    }

    public IReadOnlyList<SchoolSummary> ListSchools(string organizationId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, created_utc
            FROM schools
            WHERE organization_id = @organization_id
            ORDER BY name;
            """;
        AddParameter(command, "@organization_id", organizationId);
        using var reader = command.ExecuteReader();
        var schools = new List<SchoolSummary>();
        while (reader.Read())
        {
            schools.Add(new SchoolSummary(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return schools;
    }

    public SchoolSummary CreateSchool(string organizationId, string name)
    {
        var school = new SchoolSummary(NewId(), name, UtcNow());
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO schools (id, organization_id, name, created_utc)
            VALUES (@id, @organization_id, @name, @created_utc);
            """;
        AddParameter(command, "@id", school.Id);
        AddParameter(command, "@organization_id", organizationId);
        AddParameter(command, "@name", school.Name);
        AddParameter(command, "@created_utc", school.CreatedUtc);
        command.ExecuteNonQuery();
        return school;
    }

    public IReadOnlyList<string> ReadProtectionKeys()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT element_xml FROM data_protection_keys ORDER BY created_utc, id;";
        using var reader = command.ExecuteReader();
        var elements = new List<string>();
        while (reader.Read())
        {
            elements.Add(reader.GetString(0));
        }

        return elements;
    }

    public void StoreProtectionKey(string elementXml, string? friendlyName)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO data_protection_keys (id, friendly_name, element_xml, created_utc)
            VALUES (@id, @friendly_name, @element_xml, @created_utc);
            """;
        AddParameter(command, "@id", NewId());
        AddParameter(command, "@friendly_name", (object?)friendlyName ?? DBNull.Value);
        AddParameter(command, "@element_xml", elementXml);
        AddParameter(command, "@created_utc", UtcNow());
        command.ExecuteNonQuery();
    }

    private DbConnection OpenConnection()
    {
        DbConnection connection = _provider switch
        {
            "sqlite" => new SqliteConnection(_connectionString),
            "postgres" => new NpgsqlConnection(_connectionString),
            _ => throw new InvalidOperationException($"Unsupported database provider '{_provider}'.")
        };
        connection.Open();
        return connection;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static string NewId() => Guid.NewGuid().ToString("N");
    private static string UtcNow() => DateTimeOffset.UtcNow.ToString("O");
}

public sealed record AccountInfo(
    string UserId,
    string Email,
    string DisplayName,
    string PasswordHash,
    string Role,
    string? OrganizationId);

public sealed record OrganizationSummary(string Id, string Name, string CreatedUtc);
public sealed record SchoolSummary(string Id, string Name, string CreatedUtc);
