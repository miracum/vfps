using EntityFramework.Exceptions.Sqlite;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Vfps.Config;
using Vfps.Data.Models;
using Vfps.PseudonymGenerators;

namespace Vfps.Tests.ServiceTests;

public class ServiceTestBase : IDisposable
{
    private bool disposedValue;
    private readonly SqliteConnection _connection;

    // Set only for a connection per context - see the constructor taking connectionPerContext.
    private readonly string? _connectionString;
    private readonly string? _databasePath;

    public ServiceTestBase()
        : this(connectionPerContext: false) { }

    /// <param name="connectionPerContext">
    /// Gives every DbContext a connection of its own, to a database file, rather than sharing one
    /// connection to an in-memory database - as in production, where each context draws its own
    /// connection from the pool. For tests whose code under test uses several contexts at once: a
    /// SqliteConnection isn't safe to use from more than one thread, and concurrent commands on
    /// the shared one fail. Slower, which is why it isn't the default.
    /// </param>
    protected ServiceTestBase(bool connectionPerContext)
    {
        if (connectionPerContext)
        {
            _databasePath = Path.Combine(Path.GetTempPath(), $"vfps-tests-{Guid.NewGuid():N}.db");
            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = _databasePath,
                // Not pooled, so that disposing the last connection releases the file for deletion.
                Pooling = false,
            }.ToString();
            _connection = new SqliteConnection(_connectionString);
            _connection.Open();

            // Writers then don't block readers, and concurrent writers wait for each other - which
            // Microsoft.Data.Sqlite does by retrying a busy statement until its command timeout.
            using var command = _connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=WAL;";
            command.ExecuteNonQuery();
        }
        else
        {
            _connection = new SqliteConnection("Filename=:memory:;Cache=Private");
            _connection.Open();
        }

        InMemoryPseudonymContext = new PseudonymContext(BuildContextOptions());
        ContextFactory = new TestPseudonymContextFactory(BuildContextOptions);

        var existingNamespace = new Data.Models.Namespace
        {
            Name = "existingNamespace",
            Description = "existing namespace description",
            PseudonymLength = 32,
            CreatedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            PseudonymGenerationMethod = PseudonymGenerationMethod.Unspecified,
            PseudonymPrefix = "",
            PseudonymSuffix = "",
        };

        var emptyNamespace = new Data.Models.Namespace
        {
            Name = "emptyNamespace",
            Description = "existing empty namespace",
            PseudonymLength = 32,
            CreatedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            PseudonymGenerationMethod = PseudonymGenerationMethod.SecureRandomBase64UrlEncoded,
            PseudonymPrefix = "pre-",
            PseudonymSuffix = "-suf",
        };

        var multiPsnNamespace = new Data.Models.Namespace
        {
            Name = "multiPsnNamespace",
            Description = "existing namespace allowing multiple pseudonyms per original value",
            PseudonymLength = 16,
            CreatedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            PseudonymGenerationMethod = PseudonymGenerationMethod.FullRandomHexEncoded,
            PseudonymPrefix = "",
            PseudonymSuffix = "",
            AllowsMultiplePseudonyms = true,
        };

        var existingPseudonym = new Data.Models.Pseudonym
        {
            NamespaceName = "existingNamespace",
            CreatedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            OriginalValue = "an original value",
            PseudonymValue = "existingPseudonym",
        };

        InMemoryPseudonymContext.Database.EnsureCreated();
        InMemoryPseudonymContext.Namespaces.AddRange(
            existingNamespace,
            emptyNamespace,
            multiPsnNamespace
        );
        InMemoryPseudonymContext.Pseudonyms.AddRange(existingPseudonym);
        InMemoryPseudonymContext.SaveChanges();
        InMemoryPseudonymContext.ChangeTracker.Clear();
    }

    protected PseudonymContext InMemoryPseudonymContext { get; }

    private DbContextOptions<PseudonymContext> BuildContextOptions() =>
        (
            _connectionString is null
                ? new DbContextOptionsBuilder<PseudonymContext>().UseSqlite(_connection)
                : new DbContextOptionsBuilder<PseudonymContext>().UseSqlite(_connectionString)
        )
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .UseExceptionProcessor()
            .UseSnakeCaseNamingConvention()
            .Options;

    /// <summary>
    /// A permission checker with authorization disabled (the default) - every check passes,
    /// matching this codebase's off-by-default idiom. Pass a populated
    /// <see cref="AuthorizationConfig"/> and the <paramref name="grants"/> to resolve against
    /// (see <see cref="Grants"/>) to test actual enforcement.
    /// </summary>
    protected static INamespacePermissionChecker CreatePermissionChecker(
        AuthorizationConfig? config = null,
        params NamespaceAccessGrant[] grants
    ) =>
        new NamespacePermissionChecker(
            Options.Create(config ?? new AuthorizationConfig()),
            new StaticNamespaceAccessGrantCache(grants)
        );

    /// <summary>The creator test writes store pseudonyms under, where the test doesn't care who.</summary>
    protected static PseudonymCreator TestCreator { get; } = new("test-subject");

    /// <summary>A principal directory over the test database, as every app service here gets one.</summary>
    protected PrincipalDirectory CreatePrincipalDirectory() =>
        new(new PrincipalRepository(ContextFactory));

    protected PseudonymAppService CreatePseudonymAppService(
        INamespaceRepository namespaceRepository,
        IPseudonymRepository pseudonymRepository,
        AuthorizationConfig? config = null,
        params NamespaceAccessGrant[] grants
    ) =>
        new(
            namespaceRepository,
            pseudonymRepository,
            CreatePermissionChecker(config, grants),
            new PseudonymizationMethodsLookup(),
            DataProtectionProvider,
            CreatePrincipalDirectory(),
            new PseudonymCountRepository(ContextFactory)
        );

    /// <summary>
    /// One in-memory key ring per test, shared by every app service the test creates - the
    /// stand-in for the deployment-wide ring, so that a page token issued by one instance is
    /// readable by another, as across replicas in production.
    /// </summary>
    protected IDataProtectionProvider DataProtectionProvider { get; } =
        new EphemeralDataProtectionProvider();

    /// <summary>
    /// What every repository is constructed with - the test stand-in for the
    /// <see cref="IDbContextFactory{PseudonymContext}"/> they open a context from per call in
    /// production.
    /// </summary>
    protected IDbContextFactory<PseudonymContext> ContextFactory { get; }

    /// <summary>
    /// Every "new" DbContext this factory produces shares the same open SQLite connection as
    /// <see cref="InMemoryPseudonymContext"/> (a private, connection-scoped in-memory database
    /// otherwise wouldn't be visible across separate connections/contexts), so it sees the same
    /// test data.
    /// </summary>
    private sealed class TestPseudonymContextFactory(
        Func<DbContextOptions<PseudonymContext>> optionsFactory
    ) : IDbContextFactory<PseudonymContext>
    {
        public PseudonymContext CreateDbContext() => new(optionsFactory());

        public Task<PseudonymContext> CreateDbContextAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult(CreateDbContext());
    }

    protected NamespaceAppService CreateNamespaceAppService(
        INamespaceRepository namespaceRepository,
        AuthorizationConfig? config = null,
        params NamespaceAccessGrant[] grants
    ) => CreateNamespaceAppService(namespaceRepository, null, config, grants);

    /// <param name="methodsLookup">
    /// The generation methods available to this service, for tests that care whether a
    /// value-dependent method (VOPRF) is configured. Null means none is - the default.
    /// </param>
    protected NamespaceAppService CreateNamespaceAppService(
        INamespaceRepository namespaceRepository,
        PseudonymizationMethodsLookup? methodsLookup,
        AuthorizationConfig? config = null,
        params NamespaceAccessGrant[] grants
    ) =>
        new(
            namespaceRepository,
            new PseudonymCountRepository(ContextFactory),
            CreatePermissionChecker(config, grants),
            new StaticNamespaceAccessGrantCache(grants),
            methodsLookup ?? new PseudonymizationMethodsLookup()
        );

    protected ProjectAppService CreateProjectAppService(
        AuthorizationConfig? config = null,
        params NamespaceAccessGrant[] grants
    ) =>
        new(
            new ProjectRepository(ContextFactory),
            new NamespaceRepository(ContextFactory),
            CreatePermissionChecker(config, grants)
        );

    protected virtual void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                InMemoryPseudonymContext.Dispose();
                _connection.Dispose();

                if (_databasePath is not null)
                {
                    foreach (var suffix in new[] { "", "-wal", "-shm" })
                    {
                        File.Delete(_databasePath + suffix);
                    }
                }
            }

            disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
