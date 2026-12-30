CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE member_tiers (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        name character varying(50) NOT NULL,
        min_spending numeric(18,2) NOT NULL,
        point_rate numeric(5,4) NOT NULL,
        discount_rate numeric(5,4) NOT NULL,
        display_color character varying(20),
        CONSTRAINT "PK_member_tiers" PRIMARY KEY (id),
        CONSTRAINT ck_member_tiers_name CHECK (name IN ('Normal','Silver','Gold','VIP'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE resources (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        code character varying(50) NOT NULL,
        description character varying(200),
        CONSTRAINT "PK_resources" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stores (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        name character varying(200) NOT NULL,
        address character varying(500),
        phone character varying(20),
        timezone character varying(50) NOT NULL DEFAULT 'Asia/Ho_Chi_Minh',
        currency_code character varying(3) NOT NULL DEFAULT 'VND',
        tax_code character varying(20),
        receipt_header text,
        receipt_footer text,
        is_active boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_stores" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE suppliers (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        name character varying(200) NOT NULL,
        tax_code character varying(20),
        contact_name character varying(100),
        phone character varying(20),
        email character varying(100),
        address character varying(500),
        credit_terms character varying(200),
        is_active boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_suppliers" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE translations (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        language_code character varying(5) NOT NULL,
        key character varying(200) NOT NULL,
        value text NOT NULL,
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_translations" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE customers (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        name character varying(200) NOT NULL,
        phone character varying(20) NOT NULL,
        email character varying(100),
        dob date,
        barcode character varying(50),
        member_tier_id uuid NOT NULL,
        total_spending numeric(18,2) NOT NULL,
        is_active boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_customers" PRIMARY KEY (id),
        CONSTRAINT "FK_customers_member_tiers_member_tier_id" FOREIGN KEY (member_tier_id) REFERENCES member_tiers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE permissions (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        resource_id uuid NOT NULL,
        action character varying(20) NOT NULL,
        code character varying(80) NOT NULL,
        description character varying(200),
        CONSTRAINT "PK_permissions" PRIMARY KEY (id),
        CONSTRAINT ck_permissions_action CHECK (action IN ('Create','Read','Update','Delete','Approve','Export','Override')),
        CONSTRAINT "FK_permissions_resources_resource_id" FOREIGN KEY (resource_id) REFERENCES resources (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE categories (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        parent_id uuid,
        name character varying(200) NOT NULL,
        display_order integer NOT NULL,
        image_url character varying(500),
        is_visible boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_categories" PRIMARY KEY (id),
        CONSTRAINT "FK_categories_categories_parent_id" FOREIGN KEY (parent_id) REFERENCES categories (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_categories_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE roles (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid,
        name character varying(100) NOT NULL,
        description character varying(500),
        is_system_role boolean NOT NULL DEFAULT FALSE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_roles" PRIMARY KEY (id),
        CONSTRAINT "FK_roles_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE system_configs (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid,
        key character varying(100) NOT NULL,
        value text NOT NULL,
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_system_configs" PRIMARY KEY (id),
        CONSTRAINT "FK_system_configs_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE chat_conversations (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        customer_id uuid,
        session_id character varying(100) NOT NULL,
        message_count integer NOT NULL,
        started_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        ended_at timestamp with time zone,
        CONSTRAINT "PK_chat_conversations" PRIMARY KEY (id),
        CONSTRAINT "FK_chat_conversations_customers_customer_id" FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE SET NULL,
        CONSTRAINT "FK_chat_conversations_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE loyalty_accounts (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        customer_id uuid NOT NULL,
        points_balance numeric(18,2) NOT NULL,
        last_updated timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_loyalty_accounts" PRIMARY KEY (id),
        CONSTRAINT ck_loyalty_accounts_points_balance CHECK (points_balance >= 0),
        CONSTRAINT "FK_loyalty_accounts_customers_customer_id" FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE products (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        category_id uuid NOT NULL,
        name character varying(300) NOT NULL,
        description text,
        brand character varying(100),
        base_unit character varying(30) NOT NULL,
        image_url character varying(500),
        status character varying(20) NOT NULL DEFAULT 'Active',
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_products" PRIMARY KEY (id),
        CONSTRAINT ck_products_status CHECK (status IN ('Active','Inactive')),
        CONSTRAINT "FK_products_categories_category_id" FOREIGN KEY (category_id) REFERENCES categories (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_products_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE employees (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid,
        role_id uuid NOT NULL,
        is_chain_owner boolean NOT NULL,
        name character varying(200) NOT NULL,
        username character varying(50) NOT NULL,
        password_hash character varying(255) NOT NULL,
        pin_hash character varying(255) NOT NULL,
        pin_lookup_hash char(64),
        failed_login_count smallint NOT NULL,
        locked_until timestamp with time zone,
        is_active boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_employees" PRIMARY KEY (id),
        CONSTRAINT ck_employees_store_required_unless_chain_owner CHECK (store_id IS NOT NULL OR is_chain_owner = true),
        CONSTRAINT "FK_employees_roles_role_id" FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_employees_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE chat_messages (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        conversation_id uuid NOT NULL,
        sender character varying(10) NOT NULL,
        content text NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_chat_messages" PRIMARY KEY (id),
        CONSTRAINT ck_chat_messages_sender CHECK (sender IN ('Customer','Bot')),
        CONSTRAINT "FK_chat_messages_chat_conversations_conversation_id" FOREIGN KEY (conversation_id) REFERENCES chat_conversations (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE skus (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        product_id uuid NOT NULL,
        store_id uuid NOT NULL,
        sku_code character varying(50) NOT NULL,
        barcode character varying(50) NOT NULL,
        attributes_json text,
        cost_price numeric(18,2) NOT NULL,
        sell_price numeric(18,2) NOT NULL,
        tax_rate numeric(5,2) NOT NULL DEFAULT 0.0,
        is_active boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        updated_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_skus" PRIMARY KEY (id),
        CONSTRAINT ck_skus_cost_price CHECK (cost_price >= 0),
        CONSTRAINT ck_skus_sell_price CHECK (sell_price >= 0),
        CONSTRAINT ck_skus_tax_rate CHECK (tax_rate IN (0,5,8,10)),
        CONSTRAINT "FK_skus_products_product_id" FOREIGN KEY (product_id) REFERENCES products (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_skus_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE audit_logs (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid,
        employee_id uuid,
        action character varying(50) NOT NULL,
        entity_type character varying(50) NOT NULL,
        entity_id uuid NOT NULL,
        description character varying(500),
        ip_address character varying(45),
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_audit_logs" PRIMARY KEY (id),
        CONSTRAINT "FK_audit_logs_employees_employee_id" FOREIGN KEY (employee_id) REFERENCES employees (id) ON DELETE SET NULL,
        CONSTRAINT "FK_audit_logs_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE employee_store_access (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        employee_id uuid NOT NULL,
        store_id uuid NOT NULL,
        granted_by uuid,
        granted_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_employee_store_access" PRIMARY KEY (id),
        CONSTRAINT "FK_employee_store_access_employees_employee_id" FOREIGN KEY (employee_id) REFERENCES employees (id) ON DELETE CASCADE,
        CONSTRAINT "FK_employee_store_access_employees_granted_by" FOREIGN KEY (granted_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_employee_store_access_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE promotions (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        name character varying(200) NOT NULL,
        type character varying(20) NOT NULL,
        value numeric(18,2) NOT NULL,
        min_order_amount numeric(18,2) NOT NULL,
        max_discount_amount numeric(18,2),
        conditions_json text,
        priority integer NOT NULL,
        is_stackable boolean NOT NULL,
        is_exclusive boolean NOT NULL,
        applies_to character varying(20) NOT NULL,
        valid_from timestamp with time zone NOT NULL,
        valid_to timestamp with time zone,
        status character varying(20) NOT NULL DEFAULT 'Active',
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_promotions" PRIMARY KEY (id),
        CONSTRAINT ck_promotions_applies_to CHECK (applies_to IN ('All','Category','SKU')),
        CONSTRAINT ck_promotions_status CHECK (status IN ('Active','Inactive')),
        CONSTRAINT ck_promotions_type CHECK (type IN ('PercentSku','FixedSku','BuyXGetY','CartPercent','CartFixed','HappyHour')),
        CONSTRAINT ck_promotions_valid_range CHECK (valid_to IS NULL OR valid_to >= valid_from),
        CONSTRAINT ck_promotions_value CHECK (value >= 0),
        CONSTRAINT "FK_promotions_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_promotions_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE refresh_tokens (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        employee_id uuid NOT NULL,
        token_hash character varying(255) NOT NULL,
        expires_at timestamp with time zone NOT NULL,
        revoked_at timestamp with time zone,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_refresh_tokens" PRIMARY KEY (id),
        CONSTRAINT "FK_refresh_tokens_employees_employee_id" FOREIGN KEY (employee_id) REFERENCES employees (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE role_permissions (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        role_id uuid NOT NULL,
        permission_id uuid NOT NULL,
        granted_by uuid,
        granted_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_role_permissions" PRIMARY KEY (id),
        CONSTRAINT "FK_role_permissions_employees_granted_by" FOREIGN KEY (granted_by) REFERENCES employees (id) ON DELETE SET NULL,
        CONSTRAINT "FK_role_permissions_permissions_permission_id" FOREIGN KEY (permission_id) REFERENCES permissions (id) ON DELETE CASCADE,
        CONSTRAINT "FK_role_permissions_roles_role_id" FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE shifts (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        employee_id uuid NOT NULL,
        opening_cash numeric(18,2) NOT NULL,
        closing_cash numeric(18,2),
        actual_cash numeric(18,2),
        status character varying(20) NOT NULL DEFAULT 'Open',
        note text,
        opened_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        closed_at timestamp with time zone,
        CONSTRAINT "PK_shifts" PRIMARY KEY (id),
        CONSTRAINT ck_shifts_actual_cash CHECK (actual_cash IS NULL OR actual_cash >= 0),
        CONSTRAINT ck_shifts_closing_cash CHECK (closing_cash IS NULL OR closing_cash >= 0),
        CONSTRAINT ck_shifts_opening_cash CHECK (opening_cash >= 0),
        CONSTRAINT ck_shifts_status CHECK (status IN ('Open','Closed')),
        CONSTRAINT "FK_shifts_employees_employee_id" FOREIGN KEY (employee_id) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_shifts_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_in_vouchers (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        supplier_id uuid NOT NULL,
        total_amount numeric(18,2) NOT NULL,
        status character varying(20) NOT NULL DEFAULT 'Completed',
        note text,
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_stock_in_vouchers" PRIMARY KEY (id),
        CONSTRAINT ck_stock_in_vouchers_status CHECK (status IN ('Draft','Completed','Cancelled')),
        CONSTRAINT ck_stock_in_vouchers_total_amount CHECK (total_amount >= 0),
        CONSTRAINT "FK_stock_in_vouchers_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_in_vouchers_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_in_vouchers_suppliers_supplier_id" FOREIGN KEY (supplier_id) REFERENCES suppliers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_takes (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        status character varying(20) NOT NULL DEFAULT 'Draft',
        created_by uuid NOT NULL,
        approved_by uuid,
        note text,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        approved_at timestamp with time zone,
        CONSTRAINT "PK_stock_takes" PRIMARY KEY (id),
        CONSTRAINT ck_stock_takes_status CHECK (status IN ('Draft','Pending','Approved')),
        CONSTRAINT "FK_stock_takes_employees_approved_by" FOREIGN KEY (approved_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_takes_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_takes_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE price_lists (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        price numeric(18,2) NOT NULL,
        valid_from timestamp with time zone NOT NULL,
        valid_to timestamp with time zone,
        customer_group character varying(50),
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_price_lists" PRIMARY KEY (id),
        CONSTRAINT ck_price_lists_price CHECK (price >= 0),
        CONSTRAINT ck_price_lists_valid_range CHECK (valid_to IS NULL OR valid_to >= valid_from),
        CONSTRAINT "FK_price_lists_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_price_lists_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE CASCADE,
        CONSTRAINT "FK_price_lists_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_batches (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        batch_no character varying(50) NOT NULL,
        qty numeric(18,3) NOT NULL,
        expiry_date date,
        received_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_stock_batches" PRIMARY KEY (id),
        CONSTRAINT ck_stock_batches_qty CHECK (qty >= 0),
        CONSTRAINT "FK_stock_batches_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_batches_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_entries (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        qty_on_hand numeric(18,3) NOT NULL,
        min_stock numeric(18,3) NOT NULL,
        last_updated timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_stock_entries" PRIMARY KEY (id),
        CONSTRAINT ck_stock_entries_qty_on_hand CHECK (qty_on_hand >= 0),
        CONSTRAINT "FK_stock_entries_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_entries_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE unit_conversions (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        sku_id uuid NOT NULL,
        unit_name character varying(30) NOT NULL,
        conversion_factor numeric(18,4) NOT NULL,
        sell_price numeric(18,2) NOT NULL,
        CONSTRAINT "PK_unit_conversions" PRIMARY KEY (id),
        CONSTRAINT ck_unit_conversions_conversion_factor CHECK (conversion_factor > 0),
        CONSTRAINT ck_unit_conversions_sell_price CHECK (sell_price >= 0),
        CONSTRAINT "FK_unit_conversions_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE promotion_targets (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        promotion_id uuid NOT NULL,
        category_id uuid,
        sku_id uuid,
        CONSTRAINT "PK_promotion_targets" PRIMARY KEY (id),
        CONSTRAINT ck_promotion_targets_exactly_one_target CHECK ((category_id IS NOT NULL AND sku_id IS NULL) OR (category_id IS NULL AND sku_id IS NOT NULL)),
        CONSTRAINT "FK_promotion_targets_categories_category_id" FOREIGN KEY (category_id) REFERENCES categories (id) ON DELETE CASCADE,
        CONSTRAINT "FK_promotion_targets_promotions_promotion_id" FOREIGN KEY (promotion_id) REFERENCES promotions (id) ON DELETE CASCADE,
        CONSTRAINT "FK_promotion_targets_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE vouchers (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        promotion_id uuid NOT NULL,
        code character varying(50) NOT NULL,
        max_uses integer NOT NULL,
        used_count integer NOT NULL,
        per_customer_limit integer NOT NULL DEFAULT 1,
        expires_at timestamp with time zone,
        is_active boolean NOT NULL DEFAULT TRUE,
        CONSTRAINT "PK_vouchers" PRIMARY KEY (id),
        CONSTRAINT ck_vouchers_max_uses CHECK (max_uses > 0),
        CONSTRAINT ck_vouchers_used_count CHECK (used_count <= max_uses),
        CONSTRAINT "FK_vouchers_promotions_promotion_id" FOREIGN KEY (promotion_id) REFERENCES promotions (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE orders (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        shift_id uuid NOT NULL,
        customer_id uuid,
        status character varying(20) NOT NULL DEFAULT 'Draft',
        currency_code character varying(3) NOT NULL DEFAULT 'VND',
        subtotal numeric(18,2) NOT NULL,
        discount_total numeric(18,2) NOT NULL,
        tax_total numeric(18,2) NOT NULL,
        grand_total numeric(18,2) NOT NULL,
        note text,
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        paid_at timestamp with time zone,
        CONSTRAINT "PK_orders" PRIMARY KEY (id),
        CONSTRAINT ck_orders_status CHECK (status IN ('Draft','Confirmed','Paid','Cancelled')),
        CONSTRAINT "FK_orders_customers_customer_id" FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE SET NULL,
        CONSTRAINT "FK_orders_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_orders_shifts_shift_id" FOREIGN KEY (shift_id) REFERENCES shifts (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_orders_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_in_voucher_items (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        voucher_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        qty numeric(18,3) NOT NULL,
        unit_price numeric(18,2) NOT NULL,
        total_price numeric(18,2) NOT NULL,
        CONSTRAINT "PK_stock_in_voucher_items" PRIMARY KEY (id),
        CONSTRAINT ck_stock_in_voucher_items_qty CHECK (qty > 0),
        CONSTRAINT ck_stock_in_voucher_items_total_price CHECK (total_price >= 0),
        CONSTRAINT ck_stock_in_voucher_items_unit_price CHECK (unit_price >= 0),
        CONSTRAINT "FK_stock_in_voucher_items_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_in_voucher_items_stock_in_vouchers_voucher_id" FOREIGN KEY (voucher_id) REFERENCES stock_in_vouchers (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE supplier_payments (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        supplier_id uuid NOT NULL,
        voucher_id uuid,
        amount numeric(18,2) NOT NULL,
        method character varying(20) NOT NULL,
        paid_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        created_by uuid NOT NULL,
        note text,
        CONSTRAINT "PK_supplier_payments" PRIMARY KEY (id),
        CONSTRAINT ck_supplier_payments_amount CHECK (amount > 0),
        CONSTRAINT ck_supplier_payments_method CHECK (method IN ('Cash','BankTransfer','Other')),
        CONSTRAINT "FK_supplier_payments_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_supplier_payments_stock_in_vouchers_voucher_id" FOREIGN KEY (voucher_id) REFERENCES stock_in_vouchers (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_supplier_payments_suppliers_supplier_id" FOREIGN KEY (supplier_id) REFERENCES suppliers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_take_items (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        take_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        system_qty numeric(18,3) NOT NULL,
        actual_qty numeric(18,3) NOT NULL,
        diff_qty numeric(18,3) GENERATED ALWAYS AS (actual_qty - system_qty) STORED NOT NULL,
        note text,
        CONSTRAINT "PK_stock_take_items" PRIMARY KEY (id),
        CONSTRAINT "FK_stock_take_items_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_take_items_stock_takes_take_id" FOREIGN KEY (take_id) REFERENCES stock_takes (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE invoices (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        order_id uuid NOT NULL,
        invoice_no character varying(30) NOT NULL,
        buyer_name character varying(200),
        buyer_tax_code character varying(20),
        buyer_address character varying(500),
        total_before_tax numeric(18,2) NOT NULL,
        tax_amount numeric(18,2) NOT NULL,
        grand_total numeric(18,2) NOT NULL,
        issued_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_invoices" PRIMARY KEY (id),
        CONSTRAINT "FK_invoices_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE order_discounts (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        order_id uuid NOT NULL,
        promotion_id uuid,
        voucher_id uuid,
        discount_amount numeric(18,2) NOT NULL,
        description character varying(300),
        applied_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_order_discounts" PRIMARY KEY (id),
        CONSTRAINT ck_order_discounts_amount CHECK (discount_amount >= 0),
        CONSTRAINT ck_order_discounts_source CHECK (promotion_id IS NOT NULL OR voucher_id IS NOT NULL),
        CONSTRAINT "FK_order_discounts_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE CASCADE,
        CONSTRAINT "FK_order_discounts_promotions_promotion_id" FOREIGN KEY (promotion_id) REFERENCES promotions (id),
        CONSTRAINT "FK_order_discounts_vouchers_voucher_id" FOREIGN KEY (voucher_id) REFERENCES vouchers (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE order_items (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        order_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        qty numeric(18,3) NOT NULL,
        unit_price numeric(18,2) NOT NULL,
        discount_amount numeric(18,2) NOT NULL,
        tax_amount numeric(18,2) NOT NULL,
        line_total numeric(18,2) NOT NULL,
        CONSTRAINT "PK_order_items" PRIMARY KEY (id),
        CONSTRAINT ck_order_items_qty CHECK (qty > 0),
        CONSTRAINT ck_order_items_unit_price CHECK (unit_price >= 0),
        CONSTRAINT "FK_order_items_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE CASCADE,
        CONSTRAINT "FK_order_items_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE payments (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        order_id uuid NOT NULL,
        method character varying(20) NOT NULL,
        amount numeric(18,2) NOT NULL,
        change_amount numeric(18,2),
        transaction_ref character varying(100),
        status character varying(20) NOT NULL DEFAULT 'Pending',
        gateway_response_json text,
        paid_at timestamp with time zone,
        CONSTRAINT "PK_payments" PRIMARY KEY (id),
        CONSTRAINT ck_payments_amount CHECK (amount > 0),
        CONSTRAINT ck_payments_change_amount CHECK (change_amount IS NULL OR change_amount >= 0),
        CONSTRAINT ck_payments_method CHECK (method IN ('Cash','MoMo','VietQR','Card','Points')),
        CONSTRAINT ck_payments_status CHECK (status IN ('Pending','Success','Failed','Timeout')),
        CONSTRAINT "FK_payments_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE point_transactions (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        customer_id uuid NOT NULL,
        points numeric(18,2) NOT NULL,
        type character varying(20) NOT NULL,
        order_id uuid,
        note text,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_point_transactions" PRIMARY KEY (id),
        CONSTRAINT ck_point_transactions_type CHECK (type IN ('Earn','Redeem','Adjust')),
        CONSTRAINT "FK_point_transactions_customers_customer_id" FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE CASCADE,
        CONSTRAINT "FK_point_transactions_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE stock_transactions (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        store_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        type character varying(20) NOT NULL,
        qty numeric(18,3) NOT NULL,
        order_id uuid,
        stock_in_voucher_id uuid,
        note text,
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_stock_transactions" PRIMARY KEY (id),
        CONSTRAINT ck_stock_transactions_type CHECK (type IN ('StockIn','SaleOut','Dispose','Adjust')),
        CONSTRAINT "FK_stock_transactions_employees_created_by" FOREIGN KEY (created_by) REFERENCES employees (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_transactions_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_transactions_skus_sku_id" FOREIGN KEY (sku_id) REFERENCES skus (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_transactions_stock_in_vouchers_stock_in_voucher_id" FOREIGN KEY (stock_in_voucher_id) REFERENCES stock_in_vouchers (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_stock_transactions_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE TABLE voucher_usages (
        id uuid NOT NULL DEFAULT (gen_random_uuid()),
        voucher_id uuid NOT NULL,
        customer_id uuid NOT NULL,
        order_id uuid NOT NULL,
        used_at timestamp with time zone NOT NULL DEFAULT (NOW()),
        CONSTRAINT "PK_voucher_usages" PRIMARY KEY (id),
        CONSTRAINT "FK_voucher_usages_customers_customer_id" FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_voucher_usages_orders_order_id" FOREIGN KEY (order_id) REFERENCES orders (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_voucher_usages_vouchers_voucher_id" FOREIGN KEY (voucher_id) REFERENCES vouchers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_audit_logs_employee_id_created_at" ON audit_logs (employee_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_audit_logs_entity_type_entity_id" ON audit_logs (entity_type, entity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_audit_logs_store_id" ON audit_logs (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_categories_parent_id" ON categories (parent_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_categories_store_id" ON categories (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_chat_conversations_customer_id" ON chat_conversations (customer_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_chat_conversations_session_id" ON chat_conversations (session_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_chat_conversations_store_id" ON chat_conversations (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_chat_messages_conversation_id_created_at" ON chat_messages (conversation_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_customers_barcode" ON customers (barcode);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_customers_member_tier_id" ON customers (member_tier_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_customers_phone" ON customers (phone);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_employee_store_access_employee_id_store_id" ON employee_store_access (employee_id, store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_employee_store_access_granted_by" ON employee_store_access (granted_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_employee_store_access_store_id" ON employee_store_access (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_employees_role_id" ON employees (role_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_employees_store_id_pin_lookup_hash" ON employees (store_id, pin_lookup_hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_employees_username" ON employees (username);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_invoices_invoice_no" ON invoices (invoice_no);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_invoices_order_id" ON invoices (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_loyalty_accounts_customer_id" ON loyalty_accounts (customer_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_member_tiers_name" ON member_tiers (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_order_discounts_order_id" ON order_discounts (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_order_discounts_promotion_id" ON order_discounts (promotion_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_order_discounts_voucher_id" ON order_discounts (voucher_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_order_items_order_id" ON order_items (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_order_items_sku_id" ON order_items (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_orders_created_by" ON orders (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_orders_customer_id" ON orders (customer_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_orders_shift_id" ON orders (shift_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_orders_store_id_created_at" ON orders (store_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_payments_method_transaction_ref" ON payments (method, transaction_ref);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_payments_order_id" ON payments (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_permissions_code" ON permissions (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_permissions_resource_id_action" ON permissions (resource_id, action);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_point_transactions_customer_id_created_at" ON point_transactions (customer_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_point_transactions_order_id" ON point_transactions (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_price_lists_created_by" ON price_lists (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_price_lists_sku_id" ON price_lists (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_price_lists_store_id" ON price_lists (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_products_category_id" ON products (category_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_products_store_id_status" ON products (store_id, status) WHERE status = 'Active';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_promotion_targets_category_id" ON promotion_targets (category_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_promotion_targets_promotion_id" ON promotion_targets (promotion_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_promotion_targets_sku_id" ON promotion_targets (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_promotions_created_by" ON promotions (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_promotions_store_id_status_valid_from_valid_to" ON promotions (store_id, status, valid_from, valid_to);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_refresh_tokens_employee_id_revoked_at" ON refresh_tokens (employee_id, revoked_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_refresh_tokens_token_hash" ON refresh_tokens (token_hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_resources_code" ON resources (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_role_permissions_granted_by" ON role_permissions (granted_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_role_permissions_permission_id" ON role_permissions (permission_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_role_permissions_role_id_permission_id" ON role_permissions (role_id, permission_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_roles_store_id_name" ON roles (store_id, name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_shifts_employee_id" ON shifts (employee_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_shifts_store_id_status" ON shifts (store_id, status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_skus_product_id" ON skus (product_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_skus_store_id_barcode" ON skus (store_id, barcode);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_skus_store_id_is_active" ON skus (store_id, is_active) WHERE is_active = true;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_skus_store_id_sku_code" ON skus (store_id, sku_code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_batches_expiry_date" ON stock_batches (expiry_date);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_batches_sku_id" ON stock_batches (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_stock_batches_store_id_sku_id_batch_no" ON stock_batches (store_id, sku_id, batch_no);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_entries_sku_id" ON stock_entries (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_stock_entries_store_id_sku_id" ON stock_entries (store_id, sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_in_voucher_items_sku_id" ON stock_in_voucher_items (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_in_voucher_items_voucher_id" ON stock_in_voucher_items (voucher_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_in_vouchers_created_by" ON stock_in_vouchers (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_in_vouchers_store_id" ON stock_in_vouchers (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_in_vouchers_supplier_id" ON stock_in_vouchers (supplier_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_take_items_sku_id" ON stock_take_items (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_take_items_take_id" ON stock_take_items (take_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_takes_approved_by" ON stock_takes (approved_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_takes_created_by" ON stock_takes (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_takes_store_id" ON stock_takes (store_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_transactions_created_by" ON stock_transactions (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_transactions_order_id" ON stock_transactions (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_transactions_sku_id_created_at" ON stock_transactions (sku_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_transactions_stock_in_voucher_id" ON stock_transactions (stock_in_voucher_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_stock_transactions_store_id_created_at" ON stock_transactions (store_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_supplier_payments_created_by" ON supplier_payments (created_by);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_supplier_payments_supplier_id" ON supplier_payments (supplier_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_supplier_payments_voucher_id" ON supplier_payments (voucher_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_system_configs_store_id_key" ON system_configs (store_id, key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_translations_language_code_key" ON translations (language_code, key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_unit_conversions_sku_id_unit_name" ON unit_conversions (sku_id, unit_name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_voucher_usages_customer_id" ON voucher_usages (customer_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_voucher_usages_order_id" ON voucher_usages (order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_voucher_usages_voucher_id_order_id" ON voucher_usages (voucher_id, order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_vouchers_code" ON vouchers (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    CREATE INDEX "IX_vouchers_promotion_id" ON vouchers (promotion_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260913180924_InitialPostgres') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260913180924_InitialPostgres', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260914160826_RemoveSupplierPaymentVoucherFK') THEN
    ALTER TABLE supplier_payments DROP CONSTRAINT "FK_supplier_payments_stock_in_vouchers_voucher_id";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260914160826_RemoveSupplierPaymentVoucherFK') THEN
    DROP INDEX "IX_supplier_payments_voucher_id";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260914160826_RemoveSupplierPaymentVoucherFK') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260914160826_RemoveSupplierPaymentVoucherFK', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260916111815_AddEmployeeNormalizedUsername') THEN
    ALTER TABLE employees ADD normalized_username character varying(50) GENERATED ALWAYS AS (lower(username)) STORED;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260916111815_AddEmployeeNormalizedUsername') THEN
    CREATE UNIQUE INDEX "IX_employees_normalized_username" ON employees (normalized_username);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260916111815_AddEmployeeNormalizedUsername') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260916111815_AddEmployeeNormalizedUsername', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260918071930_FixPendingChanges') THEN
    ALTER TABLE promotion_targets ADD promotion_id1 uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260918071930_FixPendingChanges') THEN
    CREATE INDEX "IX_promotion_targets_promotion_id1" ON promotion_targets (promotion_id1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260918071930_FixPendingChanges') THEN
    ALTER TABLE promotion_targets ADD CONSTRAINT "FK_promotion_targets_promotions_promotion_id1" FOREIGN KEY (promotion_id1) REFERENCES promotions (id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260918071930_FixPendingChanges') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260918071930_FixPendingChanges', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    ALTER TABLE promotion_targets DROP CONSTRAINT "FK_promotion_targets_promotions_promotion_id1";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    DROP INDEX "IX_roles_store_id_name";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    DROP INDEX "IX_promotion_targets_promotion_id1";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    ALTER TABLE promotion_targets DROP COLUMN promotion_id1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    CREATE UNIQUE INDEX "IX_roles_name" ON roles (name) WHERE store_id IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    CREATE UNIQUE INDEX "IX_roles_store_id_name" ON roles (store_id, name) WHERE store_id IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260919151146_FixPromotionTargetAndStockInVoucher') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260919151146_FixPromotionTargetAndStockInVoucher', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260925005018_AddStockInVoucherAndOrderDiscountChanges') THEN
    ALTER TABLE orders ADD applied_voucher_code text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260925005018_AddStockInVoucherAndOrderDiscountChanges') THEN
    ALTER TABLE orders ADD applied_voucher_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260925005018_AddStockInVoucherAndOrderDiscountChanges') THEN
    ALTER TABLE order_discounts ADD order_id1 uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260925005018_AddStockInVoucherAndOrderDiscountChanges') THEN
    CREATE INDEX "IX_order_discounts_order_id1" ON order_discounts (order_id1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260925005018_AddStockInVoucherAndOrderDiscountChanges') THEN
    ALTER TABLE order_discounts ADD CONSTRAINT "FK_order_discounts_orders_order_id1" FOREIGN KEY (order_id1) REFERENCES orders (id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260925005018_AddStockInVoucherAndOrderDiscountChanges') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260925005018_AddStockInVoucherAndOrderDiscountChanges', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260926021340_RenameAttributesJsonToAttributes') THEN
    ALTER TABLE skus RENAME COLUMN attributes_json TO attributes;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260926021340_RenameAttributesJsonToAttributes') THEN

                    ALTER TABLE skus 
                    ALTER COLUMN attributes TYPE jsonb 
                    USING (
                        CASE 
                            WHEN attributes IS NULL OR trim(attributes) = '' THEN NULL 
                            ELSE attributes::jsonb 
                        END
                    );
                
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260926021340_RenameAttributesJsonToAttributes') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260926021340_RenameAttributesJsonToAttributes', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927073829_PendingChanges') THEN
    ALTER TABLE orders ADD cancel_reason character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927073829_PendingChanges') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260927073829_PendingChanges', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927175756_AddInventoryStockInAndAverageCost') THEN
    ALTER TABLE stock_transactions ADD unit_cost numeric(18,2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927175756_AddInventoryStockInAndAverageCost') THEN
    ALTER TABLE stock_in_vouchers ALTER COLUMN status SET DEFAULT 'Draft';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927175756_AddInventoryStockInAndAverageCost') THEN
    ALTER TABLE stock_entries ADD average_cost numeric(18,2) NOT NULL DEFAULT 0.0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927175756_AddInventoryStockInAndAverageCost') THEN
    ALTER TABLE stock_entries ADD CONSTRAINT ck_stock_entries_average_cost CHECK (average_cost >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260927175756_AddInventoryStockInAndAverageCost') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260927175756_AddInventoryStockInAndAverageCost', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260929154131_AddUnitConversionAndPriceList') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260929154131_AddUnitConversionAndPriceList', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260929162115_FIX01_BatchNoExpiryOnVoucherItem') THEN
    ALTER TABLE stock_in_voucher_items ADD batch_no character varying(50);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260929162115_FIX01_BatchNoExpiryOnVoucherItem') THEN
    ALTER TABLE stock_in_voucher_items ADD expiry_date date;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260929162115_FIX01_BatchNoExpiryOnVoucherItem') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260929162115_FIX01_BatchNoExpiryOnVoucherItem', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    ALTER TABLE stores ADD code character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    UPDATE stores SET code = upper(replace(id::text, '-', '')) WHERE code IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    ALTER TABLE stores ALTER COLUMN code SET NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    ALTER TABLE invoices ALTER COLUMN invoice_no TYPE character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    CREATE TABLE invoice_sequences (
        store_id uuid NOT NULL,
        invoice_date date NOT NULL,
        last_value bigint NOT NULL,
        CONSTRAINT "PK_invoice_sequences" PRIMARY KEY (store_id, invoice_date),
        CONSTRAINT "FK_invoice_sequences_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    WITH legacy AS (
        SELECT o.store_id,
               CASE WHEN i.invoice_no ~ '^HD-.+-[0-9]{8}-[0-9]+$'
                    THEN to_date(substring(i.invoice_no from '-([0-9]{8})-[0-9]+$'), 'YYYYMMDD')
                    ELSE (i.issued_at AT TIME ZONE s.timezone)::date END AS invoice_date,
               CASE WHEN i.invoice_no ~ '-[0-9]{1,18}$'
                    THEN substring(i.invoice_no from '-([0-9]+)$')::bigint
                    ELSE 0 END AS sequence
        FROM invoices i
        JOIN orders o ON o.id = i.order_id
        JOIN stores s ON s.id = o.store_id
    )
    INSERT INTO invoice_sequences (store_id, invoice_date, last_value)
    SELECT store_id, invoice_date, GREATEST(count(*), max(sequence))
    FROM legacy GROUP BY store_id, invoice_date;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    CREATE UNIQUE INDEX "IX_stores_code" ON stores (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260930072305_AddStoreCodeAndInvoiceSequences') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260930072305_AddStoreCodeAndInvoiceSequences', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261001022457_RemoveEmployeeStoreAccess') THEN
    DROP TABLE employee_store_access;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261001022457_RemoveEmployeeStoreAccess') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261001022457_RemoveEmployeeStoreAccess', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261003005522_AddMemberTierPointRedemptionRate') THEN
    ALTER TABLE member_tiers ADD point_redemption_rate numeric(18,4) NOT NULL DEFAULT 1000.0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261003005522_AddMemberTierPointRedemptionRate') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261003005522_AddMemberTierPointRedemptionRate', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006051045_FixOrderDiscountNavigation') THEN
    ALTER TABLE order_discounts DROP CONSTRAINT "FK_order_discounts_orders_order_id1";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006051045_FixOrderDiscountNavigation') THEN
    DROP INDEX "IX_order_discounts_order_id1";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006051045_FixOrderDiscountNavigation') THEN
    ALTER TABLE order_discounts DROP COLUMN order_id1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006051045_FixOrderDiscountNavigation') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261006051045_FixOrderDiscountNavigation', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE vouchers ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE voucher_usages ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE unit_conversions ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE translations ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE system_configs ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE suppliers ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE supplier_payments ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stores ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_transactions ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_takes ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_take_items ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_in_vouchers ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_in_voucher_items ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_entries ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE stock_batches ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE skus ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE shifts ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE roles ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE role_permissions ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE resources ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE refresh_tokens ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE promotions ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE promotion_targets ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE products ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE price_lists ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE point_transactions ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE permissions ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE payments ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE orders ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE order_items ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE order_discounts ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE member_tiers ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE loyalty_accounts ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE invoices ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE employees ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE customers ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE chat_messages ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE chat_conversations ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE categories ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    ALTER TABLE audit_logs ALTER COLUMN id DROP DEFAULT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261006052655_UpdatePrimaryKeyGenerationToClient') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261006052655_UpdatePrimaryKeyGenerationToClient', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN
    ALTER TABLE shifts ADD register_id uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN
    CREATE TABLE pos_registers (
        id uuid NOT NULL,
        store_id uuid NOT NULL,
        name character varying(100) NOT NULL,
        code character varying(50) NOT NULL,
        is_active boolean NOT NULL DEFAULT TRUE,
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        updated_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        CONSTRAINT "PK_pos_registers" PRIMARY KEY (id),
        CONSTRAINT "FK_pos_registers_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN
    CREATE INDEX "IX_shifts_register_id_status" ON shifts (register_id, status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN
    CREATE UNIQUE INDEX "IX_pos_registers_store_id_code" ON pos_registers (store_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN

                    -- Bước 1: Tạo 1 register mặc định cho mỗi store đang có shifts,
                    -- để giữ lại dữ liệu lịch sử thay vì xóa sạch.
                    INSERT INTO pos_registers (id, store_id, name, code, is_active, created_at, updated_at)
                    SELECT DISTINCT ON (s.store_id)
                        gen_random_uuid(),
                        s.store_id,
                        'Quầy mặc định',
                        'DEFAULT',
                        true,
                        TIMEZONE('utc', now()),
                        TIMEZONE('utc', now())
                    FROM shifts s
                    WHERE s.register_id = '00000000-0000-0000-0000-000000000000'
                      AND s.store_id IS NOT NULL
                    ON CONFLICT DO NOTHING;

                    -- Bước 2: Cập nhật các shifts dùng zero-UUID sang register mặc định của đúng store.
                    UPDATE shifts s
                    SET register_id = r.id
                    FROM pos_registers r
                    WHERE r.code = 'DEFAULT'
                      AND r.store_id = s.store_id
                      AND s.register_id = '00000000-0000-0000-0000-000000000000';

                    -- Bước 3: Chỉ xóa các hàng thực sự không thể gắn vào register hợp lệ.
                    DELETE FROM shifts
                    WHERE register_id NOT IN (SELECT id FROM pos_registers);
                
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN
    ALTER TABLE shifts ADD CONSTRAINT "FK_shifts_pos_registers_register_id" FOREIGN KEY (register_id) REFERENCES pos_registers (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261007043345_AddPosRegisterAndShiftRelation') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261007043345_AddPosRegisterAndShiftRelation', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261008033428_UpdateRbacPermissionActionLength') THEN
    ALTER TABLE permissions DROP CONSTRAINT ck_permissions_action;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261008033428_UpdateRbacPermissionActionLength') THEN
    ALTER TABLE permissions ALTER COLUMN action TYPE character varying(50);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261008033428_UpdateRbacPermissionActionLength') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261008033428_UpdateRbacPermissionActionLength', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261022104819_AddQrPaymentMerchantReference') THEN
    ALTER TABLE payments ADD merchant_reference character varying(25);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261022104819_AddQrPaymentMerchantReference') THEN
    CREATE UNIQUE INDEX "IX_payments_method_merchant_reference" ON payments (method, merchant_reference);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261022104819_AddQrPaymentMerchantReference') THEN
    CREATE UNIQUE INDEX "IX_payments_pending_qr" ON payments (order_id, method) WHERE status = 'Pending' AND merchant_reference IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261022104819_AddQrPaymentMerchantReference') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261022104819_AddQrPaymentMerchantReference', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025100000_AddOrderPaidAtDashboardIndex') THEN
    CREATE INDEX "IX_orders_store_id_paid_at" ON orders (store_id, paid_at) WHERE paid_at IS NOT NULL AND status = 'Paid';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025100000_AddOrderPaidAtDashboardIndex') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261025100000_AddOrderPaidAtDashboardIndex', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    ALTER TABLE employees ADD citizen_id character varying(12);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    ALTER TABLE employees ADD email character varying(254);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    ALTER TABLE employees ADD employment_type character varying(20);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    ALTER TABLE employees ADD hire_date date;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    ALTER TABLE employees ADD hourly_wage numeric(18,2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    ALTER TABLE employees ADD phone character varying(20);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261102021042_AddEmployeeProfile') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261102021042_AddEmployeeProfile', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE picking_orders (
        id uuid NOT NULL,
        store_id uuid NOT NULL,
        layout_id uuid NOT NULL,
        order_id uuid,
        assigned_to uuid,
        status character varying(20) NOT NULL,
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        started_at timestamp with time zone,
        completed_at timestamp with time zone,
        CONSTRAINT "PK_picking_orders" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE product_placement_histories (
        id uuid NOT NULL,
        layout_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        action character varying(30) NOT NULL,
        from_shelf_level_id uuid,
        to_shelf_level_id uuid,
        performed_by uuid NOT NULL,
        note character varying(500),
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        CONSTRAINT "PK_product_placement_histories" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE store_layouts (
        id uuid NOT NULL,
        store_id uuid NOT NULL,
        version_number integer NOT NULL,
        name character varying(200) NOT NULL,
        grid_width integer NOT NULL,
        grid_height integer NOT NULL,
        status character varying(20) NOT NULL,
        revision integer NOT NULL DEFAULT 1,
        created_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        updated_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        published_by uuid,
        published_at timestamp with time zone,
        CONSTRAINT "PK_store_layouts" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE picking_order_items (
        id uuid NOT NULL,
        picking_order_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        requested_qty numeric(18,3) NOT NULL,
        picked_qty numeric(18,3) NOT NULL,
        status character varying(20) NOT NULL,
        placement_id uuid,
        shelf_code_snapshot character varying(50) NOT NULL,
        level_number_snapshot integer NOT NULL,
        zone_name_snapshot character varying(200) NOT NULL,
        confirmed_at timestamp with time zone,
        note character varying(500),
        CONSTRAINT "PK_picking_order_items" PRIMARY KEY (id),
        CONSTRAINT "FK_picking_order_items_picking_orders_picking_order_id" FOREIGN KEY (picking_order_id) REFERENCES picking_orders (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE store_layout_cells (
        id uuid NOT NULL,
        layout_id uuid NOT NULL,
        x integer NOT NULL,
        y integer NOT NULL,
        cell_type character varying(20) NOT NULL,
        traversal_cost integer NOT NULL DEFAULT 1,
        CONSTRAINT "PK_store_layout_cells" PRIMARY KEY (id),
        CONSTRAINT "FK_store_layout_cells_store_layouts_layout_id" FOREIGN KEY (layout_id) REFERENCES store_layouts (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE store_zones (
        id uuid NOT NULL,
        layout_id uuid NOT NULL,
        code character varying(50) NOT NULL,
        name character varying(200) NOT NULL,
        color character varying(20) NOT NULL DEFAULT '#3B82F6',
        position_x integer NOT NULL,
        position_y integer NOT NULL,
        width integer NOT NULL,
        height integer NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        updated_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        CONSTRAINT "PK_store_zones" PRIMARY KEY (id),
        CONSTRAINT "FK_store_zones_store_layouts_layout_id" FOREIGN KEY (layout_id) REFERENCES store_layouts (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE shelves (
        id uuid NOT NULL,
        layout_id uuid NOT NULL,
        zone_id uuid,
        code character varying(50) NOT NULL,
        name character varying(200) NOT NULL,
        position_x integer NOT NULL,
        position_y integer NOT NULL,
        width integer NOT NULL,
        height integer NOT NULL,
        orientation character varying(20) NOT NULL,
        status character varying(20) NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        updated_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        CONSTRAINT "PK_shelves" PRIMARY KEY (id),
        CONSTRAINT "FK_shelves_store_layouts_layout_id" FOREIGN KEY (layout_id) REFERENCES store_layouts (id) ON DELETE CASCADE,
        CONSTRAINT "FK_shelves_store_zones_zone_id" FOREIGN KEY (zone_id) REFERENCES store_zones (id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE shelf_levels (
        id uuid NOT NULL,
        shelf_id uuid NOT NULL,
        level_number integer NOT NULL,
        label character varying(100),
        sort_order integer NOT NULL,
        CONSTRAINT "PK_shelf_levels" PRIMARY KEY (id),
        CONSTRAINT "FK_shelf_levels_shelves_shelf_id" FOREIGN KEY (shelf_id) REFERENCES shelves (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE TABLE product_placements (
        id uuid NOT NULL,
        shelf_level_id uuid NOT NULL,
        sku_id uuid NOT NULL,
        is_primary boolean NOT NULL,
        note character varying(500),
        updated_by uuid NOT NULL,
        created_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        updated_at timestamp with time zone NOT NULL DEFAULT (TIMEZONE('utc', now())),
        CONSTRAINT "PK_product_placements" PRIMARY KEY (id),
        CONSTRAINT "FK_product_placements_shelf_levels_shelf_level_id" FOREIGN KEY (shelf_level_id) REFERENCES shelf_levels (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE INDEX "IX_picking_order_items_picking_order_id" ON picking_order_items (picking_order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE INDEX "IX_picking_orders_store_id_status_created_at" ON picking_orders (store_id, status, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE INDEX "IX_product_placement_histories_layout_id_sku_id" ON product_placement_histories (layout_id, sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE UNIQUE INDEX "IX_product_placements_shelf_level_id_sku_id" ON product_placements (shelf_level_id, sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE INDEX "IX_product_placements_sku_id" ON product_placements (sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE UNIQUE INDEX "IX_shelf_levels_shelf_id_level_number" ON shelf_levels (shelf_id, level_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE UNIQUE INDEX "IX_shelves_layout_id_code" ON shelves (layout_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE INDEX "IX_shelves_zone_id" ON shelves (zone_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE UNIQUE INDEX "IX_store_layout_cells_layout_id_x_y" ON store_layout_cells (layout_id, x, y);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE UNIQUE INDEX "IX_store_layouts_store_id_version_number" ON store_layouts (store_id, version_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    CREATE UNIQUE INDEX "IX_store_zones_layout_id_code" ON store_zones (layout_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121010131_AddStoreLayoutCore') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261121010131_AddStoreLayoutCore', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128113626_AddScannerDevices') THEN
    CREATE TABLE scanner_devices (
        id uuid NOT NULL,
        store_id uuid NOT NULL,
        register_id uuid NOT NULL,
        name character varying(100) NOT NULL,
        secret_hash character varying(64) NOT NULL,
        is_active boolean NOT NULL,
        created_at timestamp with time zone NOT NULL,
        revoked_at timestamp with time zone,
        CONSTRAINT "PK_scanner_devices" PRIMARY KEY (id),
        CONSTRAINT "FK_scanner_devices_pos_registers_register_id" FOREIGN KEY (register_id) REFERENCES pos_registers (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_scanner_devices_stores_store_id" FOREIGN KEY (store_id) REFERENCES stores (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128113626_AddScannerDevices') THEN
    CREATE INDEX "IX_scanner_devices_register_id" ON scanner_devices (register_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128113626_AddScannerDevices') THEN
    CREATE INDEX "IX_scanner_devices_store_id_register_id" ON scanner_devices (store_id, register_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261128113626_AddScannerDevices') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261128113626_AddScannerDevices', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    ALTER TABLE payments DROP CONSTRAINT ck_payments_method;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    CREATE TABLE sepay_bank_transactions (
        id uuid NOT NULL,
        mode character varying(20) NOT NULL,
        delivery_id character varying(100) NOT NULL,
        bank_reference character varying(100) NOT NULL,
        gateway character varying(100) NOT NULL,
        account_no character varying(100) NOT NULL,
        sub_account character varying(100),
        content character varying(4000) NOT NULL,
        payment_code character varying(25),
        amount numeric(18,2) NOT NULL,
        incoming boolean NOT NULL,
        occurred_at timestamp with time zone NOT NULL,
        received_at timestamp with time zone NOT NULL,
        retry_at timestamp with time zone NOT NULL,
        attempts integer NOT NULL,
        status character varying(30) NOT NULL,
        reason character varying(100),
        store_id uuid,
        payment_id uuid,
        CONSTRAINT "PK_sepay_bank_transactions" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    CREATE TABLE sepay_reconciliation_checkpoints (
        mode character varying(20) NOT NULL,
        through timestamp with time zone NOT NULL,
        CONSTRAINT "PK_sepay_reconciliation_checkpoints" PRIMARY KEY (mode)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    ALTER TABLE payments ADD CONSTRAINT ck_payments_method CHECK (method IN ('Cash','MoMo','VietQR','BankTransfer','Card','Points'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    CREATE UNIQUE INDEX "IX_sepay_bank_transactions_mode_delivery_id" ON sepay_bank_transactions (mode, delivery_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    CREATE UNIQUE INDEX "IX_sepay_bank_transactions_mode_gateway_account_no_bank_refere~" ON sepay_bank_transactions (mode, gateway, account_no, bank_reference) WHERE bank_reference <> '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    CREATE INDEX "IX_sepay_bank_transactions_status_retry_at" ON sepay_bank_transactions (status, retry_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    CREATE INDEX "IX_sepay_bank_transactions_store_id_received_at" ON sepay_bank_transactions (store_id, received_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261129113254_AddSePayBankTransferInbox') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261129113254_AddSePayBankTransferInbox', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261130040448_AddSePayManualRecovery') THEN
    ALTER TABLE sepay_reconciliation_checkpoints ADD recovery_request_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261130040448_AddSePayManualRecovery') THEN
    ALTER TABLE sepay_reconciliation_checkpoints ADD requested_from timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261130040448_AddSePayManualRecovery') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261130040448_AddSePayManualRecovery', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    CREATE TABLE ai_order_proposals (
        id uuid NOT NULL,
        employee_id uuid NOT NULL,
        store_id uuid NOT NULL,
        shift_id uuid NOT NULL,
        customer_id uuid,
        note character varying(500),
        status character varying(30) NOT NULL,
        revision integer NOT NULL,
        created_at timestamp with time zone NOT NULL,
        expires_at timestamp with time zone NOT NULL,
        confirmed_at timestamp with time zone,
        committed_order_id uuid,
        preview_subtotal numeric(18,2) NOT NULL,
        preview_discount numeric(18,2) NOT NULL,
        preview_tax numeric(18,2) NOT NULL,
        preview_total numeric(18,2) NOT NULL,
        CONSTRAINT "PK_ai_order_proposals" PRIMARY KEY (id),
        CONSTRAINT "FK_ai_order_proposals_orders_committed_order_id" FOREIGN KEY (committed_order_id) REFERENCES orders (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    CREATE TABLE ai_order_proposal_items (
        id uuid NOT NULL,
        proposal_id uuid NOT NULL,
        original_query character varying(100) NOT NULL,
        requested_qty numeric(18,3) NOT NULL,
        resolved_sku_id uuid,
        resolution character varying(30) NOT NULL,
        product_name_snapshot character varying(500),
        sku_code_snapshot character varying(100),
        unit_price_snapshot numeric(18,2),
        qty_on_hand_snapshot numeric(18,3),
        selected_by_user boolean NOT NULL,
        CONSTRAINT "PK_ai_order_proposal_items" PRIMARY KEY (id),
        CONSTRAINT "FK_ai_order_proposal_items_ai_order_proposals_proposal_id" FOREIGN KEY (proposal_id) REFERENCES ai_order_proposals (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    CREATE INDEX "IX_ai_order_proposal_items_proposal_id_resolved_sku_id" ON ai_order_proposal_items (proposal_id, resolved_sku_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    CREATE UNIQUE INDEX "IX_ai_order_proposals_committed_order_id" ON ai_order_proposals (committed_order_id) WHERE committed_order_id IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    CREATE INDEX "IX_ai_order_proposals_employee_id_status_created_at" ON ai_order_proposals (employee_id, status, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    CREATE INDEX "IX_ai_order_proposals_store_id_status_expires_at" ON ai_order_proposals (store_id, status, expires_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201071258_AddAiOrderProposals') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261201071258_AddAiOrderProposals', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201080057_AddStoreLayoutPermissionDefaults') THEN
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
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261201080057_AddStoreLayoutPermissionDefaults') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261201080057_AddStoreLayoutPermissionDefaults', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261204084136_AddProductFullTextSearch') THEN
    ALTER TABLE products ADD search_vector tsvector GENERATED ALWAYS AS (to_tsvector('simple'::regconfig,
        regexp_replace(
            translate(lower(coalesce(name, '') || ' ' || coalesce(brand, '')),
                'àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ',
                'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd'),
            '(?<=[[:alpha:]])(?=[[:digit:]])|(?<=[[:digit:]])(?=[[:alpha:]])', ' ', 'g'))) STORED;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261204084136_AddProductFullTextSearch') THEN
    CREATE INDEX ix_products_search_vector ON products USING GIN (search_vector);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261204084136_AddProductFullTextSearch') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261204084136_AddProductFullTextSearch', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208133415_AddInventoryCountRevision') THEN
    ALTER TABLE stock_take_items ADD system_revision bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208133415_AddInventoryCountRevision') THEN
    ALTER TABLE stock_entries ADD revision bigint NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261208133415_AddInventoryCountRevision') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261208133415_AddInventoryCountRevision', '10.0.0');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218090000_AddCashierPaymentPermissionDefaults') THEN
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
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261218090000_AddCashierPaymentPermissionDefaults') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261218090000_AddCashierPaymentPermissionDefaults', '10.0.0');
    END IF;
END $EF$;
COMMIT;

