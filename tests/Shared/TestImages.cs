namespace TestSupport;

/// <summary>
/// Container images pinned once for every test project (linked with &lt;Compile Include&gt;).
/// The same PostgreSQL version is used by docker-compose.dev.yml (Tech Lead decision, M2;
/// DEV_REPORT §6.4). Scenario B's RDS engine is set to 17.x in M6.
/// </summary>
internal static class TestImages
{
    public const string Postgres = "postgres:17.11";

    /// <summary>LocalStack pinned by the Tech Lead (V0.md); needs LOCALSTACK_AUTH_TOKEN from the environment.</summary>
    public const string LocalStack = "localstack/localstack:2026.10.7";
}
