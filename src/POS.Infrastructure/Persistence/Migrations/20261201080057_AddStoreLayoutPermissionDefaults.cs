using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace POS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreLayoutPermissionDefaults : Migration
    {
        // Additive backfill for databases where layout tables were migrated without running
        // development seeders. Matches SystemPermissions and RolePermissionSeeder defaults.
        public const string SeedSql = """
INSERT INTO resources (id, code, description)
VALUES
    (gen_random_uuid(), 'store_layouts', 'Store Layout & Map Management'),
    (gen_random_uuid(), 'product_placements', 'Product Shelf Placement'),
    (gen_random_uuid(), 'picking_orders', 'Smart Picking Orders')
ON CONFLICT (code) DO NOTHING;

INSERT INTO permissions (id, resource_id, action, code, description)
SELECT gen_random_uuid(), r.id, v.action, v.code, v.description
FROM (VALUES
    ('store_layouts', 'Read', 'store_layouts:read', 'View store layout and visual floor map'),
    ('store_layouts', 'Manage', 'store_layouts:manage', 'Create and edit draft layouts'),
    ('store_layouts', 'Approve', 'store_layouts:approve', 'Publish draft layout into active layout'),
    ('product_placements', 'Read', 'product_placements:read', 'Lookup SKU location on active store shelves'),
    ('product_placements', 'Manage', 'product_placements:manage', 'Assign and move product placements'),
    ('picking_orders', 'Read', 'picking_orders:read', 'View picking routes and picking tasks'),
    ('picking_orders', 'CreateOwn', 'picking_orders:create_own', 'Create own picking order task'),
    ('picking_orders', 'ManageOwn', 'picking_orders:manage_own', 'Update and complete assigned picking order')
) AS v(resource_code, action, code, description)
JOIN resources r ON r.code = v.resource_code
ON CONFLICT (resource_id, action) DO NOTHING;

INSERT INTO role_permissions (id, role_id, permission_id, granted_at)
SELECT gen_random_uuid(), r.id, p.id, now()
FROM roles r
CROSS JOIN permissions p
JOIN resources res ON res.id = p.resource_id
WHERE r.is_system_role = TRUE AND r.store_id IS NULL
  AND res.code IN ('store_layouts', 'product_placements', 'picking_orders')
  AND (r.name IN ('Owner', 'StoreManager')
    OR (r.name = 'Cashier' AND p.code IN ('store_layouts:read', 'product_placements:read', 'picking_orders:read')))
ON CONFLICT (role_id, permission_id) DO NOTHING;
""";
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SeedSql);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve grants/resources that may have predated this additive migration or
            // been customized after deployment. No permission is silently revoked on rollback.

        }
    }
}
