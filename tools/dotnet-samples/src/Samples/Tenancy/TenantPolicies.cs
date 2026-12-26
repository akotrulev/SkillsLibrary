namespace Samples.Tenancy;

public static class TenantPolicies
{
    public const string Sql = """
        ALTER TABLE suppliers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE suppliers FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_only ON suppliers
            USING (tenant_id = current_setting('app.tenant_id')::uuid);

        ALTER TABLE audit_log ENABLE ROW LEVEL SECURITY;
        ALTER TABLE audit_log FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_only ON audit_log
            USING (tenant_id = current_setting('app.tenant_id')::uuid);

        GRANT SELECT, INSERT, UPDATE ON suppliers TO app_rw;
        GRANT SELECT, INSERT ON audit_log TO app_rw;
        """;
}
