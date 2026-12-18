using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace POS.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218090000_AddCashierPaymentPermissionDefaults")]
public sealed class AddCashierPaymentPermissionDefaults : Migration
{
    // Production deployments run schema migrations without the development role seeders.
    // Only restore the documented payment defaults of global system roles.
    public const string SeedSql = """
INSERT INTO resources (id, code, description)
VALUES (gen_random_uuid(), 'payments', 'Payment Processing')
ON CONFLICT (code) DO NOTHING;

INSERT INTO permissions (id, resource_id, action, code, description)
SELECT gen_random_uuid(), r.id, v.action, v.code, v.description
FROM (VALUES
    ('CreateOwn', 'payments:create_own', 'Create payment transactions for own orders'),
    ('Read', 'payments:read', 'View payment transaction status and details')
) AS v(action, code, description)
JOIN resources r ON r.code = 'payments'
ON CONFLICT (resource_id, action) DO NOTHING;

INSERT INTO role_permissions (id, role_id, permission_id, granted_at)
SELECT gen_random_uuid(), r.id, p.id, now()
FROM roles r CROSS JOIN permissions p
WHERE r.is_system_role = TRUE AND r.store_id IS NULL
  AND r.name IN ('Owner', 'StoreManager', 'Cashier')
  AND p.code IN ('payments:create_own', 'payments:read')
ON CONFLICT (role_id, permission_id) DO NOTHING;
""";

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(SeedSql);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve grants that may have existed before this additive repair.
    }
}
