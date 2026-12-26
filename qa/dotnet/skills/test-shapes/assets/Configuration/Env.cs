namespace Example.ApiTests.Configuration;

public static class Env
{
    public static Uri ApiBaseUrl => new(Required("API_BASE_URL"));

    public static string DatabaseConnectionString => Required("DATABASE_CONNECTION_STRING");

    public static bool IsProduction => Required("TEST_ENVIRONMENT").StartsWith("prod", StringComparison.OrdinalIgnoreCase);

    private static string Required(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Environment variable {name} is not set");
        }

        return value;
    }
}
