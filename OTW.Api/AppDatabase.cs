using Microsoft.Data.Sqlite;

namespace OTW.Api;

public sealed class AppDatabase(string databasePath)
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        ForeignKeys = true,
        DefaultTimeout = 5
    }.ToString();

    public void Initialize()
    {
        using var connection = OpenConnection();
        using (var versionCommand = connection.CreateCommand())
        {
            versionCommand.CommandText = "PRAGMA user_version;";
            var schemaVersion = Convert.ToInt32(versionCommand.ExecuteScalar());
            if (schemaVersion > 1)
            {
                throw new InvalidOperationException(
                    $"Database schema version {schemaVersion} is newer than this API supports.");
            }
        }

        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS organizations (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL COLLATE NOCASE UNIQUE,
                created_utc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS users (
                id TEXT PRIMARY KEY,
                email TEXT NOT NULL COLLATE NOCASE UNIQUE,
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
                name TEXT NOT NULL COLLATE NOCASE,
                created_utc TEXT NOT NULL,
                UNIQUE (organization_id, name)
            );
            PRAGMA user_version = 1;
            """;
        command.ExecuteNonQuery();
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
        catch (SqliteException)
        {
            return false;
        }
    }

    public bool TryCreatePlatformAdmin(string name, string email, string passwordHash)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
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
                VALUES ($id, $email, $name, $password_hash, 1, $created_utc);
                """;
            insert.Parameters.AddWithValue("$id", NewId());
            insert.Parameters.AddWithValue("$email", email);
            insert.Parameters.AddWithValue("$name", name);
            insert.Parameters.AddWithValue("$password_hash", passwordHash);
            insert.Parameters.AddWithValue("$created_utc", UtcNow());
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
            WHERE users.email = $email;
            """;
        command.Parameters.AddWithValue("$email", email);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var isPlatformAdmin = reader.GetInt64(4) == 1;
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
                VALUES ($id, $name, $created_utc);
                """;
            insertOrganization.Parameters.AddWithValue("$id", organization.Id);
            insertOrganization.Parameters.AddWithValue("$name", organization.Name);
            insertOrganization.Parameters.AddWithValue("$created_utc", organization.CreatedUtc);
            insertOrganization.ExecuteNonQuery();
        }

        using (var insertUser = connection.CreateCommand())
        {
            insertUser.Transaction = transaction;
            insertUser.CommandText = """
                INSERT INTO users (id, email, display_name, password_hash, is_platform_admin, created_utc)
                VALUES ($id, $email, $name, $password_hash, 0, $created_utc);
                """;
            insertUser.Parameters.AddWithValue("$id", userId);
            insertUser.Parameters.AddWithValue("$email", administratorEmail);
            insertUser.Parameters.AddWithValue("$name", administratorName);
            insertUser.Parameters.AddWithValue("$password_hash", administratorPasswordHash);
            insertUser.Parameters.AddWithValue("$created_utc", organization.CreatedUtc);
            insertUser.ExecuteNonQuery();
        }

        using (var insertMembership = connection.CreateCommand())
        {
            insertMembership.Transaction = transaction;
            insertMembership.CommandText = """
                INSERT INTO memberships (user_id, organization_id, role)
                VALUES ($user_id, $organization_id, 'DistrictAdmin');
                """;
            insertMembership.Parameters.AddWithValue("$user_id", userId);
            insertMembership.Parameters.AddWithValue("$organization_id", organization.Id);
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
            WHERE id = $organization_id;
            """;
        command.Parameters.AddWithValue("$organization_id", organizationId);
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
            WHERE organization_id = $organization_id
            ORDER BY name COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$organization_id", organizationId);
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
            VALUES ($id, $organization_id, $name, $created_utc);
            """;
        command.Parameters.AddWithValue("$id", school.Id);
        command.Parameters.AddWithValue("$organization_id", organizationId);
        command.Parameters.AddWithValue("$name", school.Name);
        command.Parameters.AddWithValue("$created_utc", school.CreatedUtc);
        command.ExecuteNonQuery();
        return school;
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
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
