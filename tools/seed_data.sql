-- ORAPOS COMPLETE DEMO DATASET 2026.2 (PostgreSQL 17/18, after EF migrations)
-- DEMO ONLY: 5 branches, 21 accounts, 380 SKUs per branch, historical sales,
-- active promotions, receipt identities, maps/shelves/locations and picking tasks.
-- Do not run on a real trading database. First install refuses existing orders.
-- Run this in the SAME SQL session before executing the file:
--   SET orapos.pin_lookup_secret = '<same value as backend Auth__PinLookupSecret>';
-- Never save the actual secret in this file. pgcrypto is required for BCrypt/HMAC.
-- Owner: owner / Owner@123 / PIN 888888
-- Managers: store_manager, manager02..manager05 / Manager@123
-- Manager PINs: 123456, 200002..200005
-- Cashiers: cashier01..cashier15 / Cashier@123; PIN 654321 for cashier01,
--           PIN 300002..300015 for the rest. Three cashiers belong to each branch.
-- A completed dataset is marked in system_configs; reruns verify and preserve it.
-- Customers/suppliers/loyalty tiers are shared by the chain; all branch-owned data
-- is copied with remapped IDs and verified. Receipt layout is shared by the app;
-- each branch has its own address/phone/tax code/header/footer (80mm default).
-- Scanner pairing, live SePay receipts/checkpoints and active login tokens are
-- runtime records: no fake active credentials or real bank receipts are created.
-- Historical scenarios cover September-December 2026, including future demo dates.

BEGIN;
SET client_encoding = 'UTF8';
SET TIME ZONE 'Asia/Ho_Chi_Minh';
SET LOCAL jit = off;

-- ===== Standalone account/branch bootstrap (no API Development seed required) =====
CREATE EXTENSION IF NOT EXISTS pgcrypto;
SET LOCAL search_path = public, extensions;
SELECT pg_advisory_xact_lock(7153092026);

DO $bootstrap$
DECLARE
    b record;
    r record;
    store_uuid uuid;
    role_uuid uuid;
    username_value text;
    password_value text;
    pin_value text;
    secret_value text := current_setting('orapos.pin_lookup_secret', true);
    cashier_number integer;
    employee_number integer;
BEGIN
    IF EXISTS (SELECT 1 FROM system_configs WHERE key='demo.dataset.version' AND value='2026.2' AND store_id IS NULL) THEN
        RAISE NOTICE 'Demo 2026.2 already installed: existing transactions and stock will be preserved.';
        RETURN;
    END IF;
    IF secret_value IS NULL OR length(secret_value)<16 THEN
        RAISE EXCEPTION 'Set orapos.pin_lookup_secret to the API Auth__PinLookupSecret in this SQL session before running this file. Never commit the secret.';
    END IF;
    IF EXISTS (SELECT 1 FROM orders) THEN
        RAISE EXCEPTION 'First installation requires an empty demo transaction database. Existing orders detected; use a separate demo DB.';
    END IF;
    FOR r IN SELECT * FROM (VALUES ('Owner','Chủ chuỗi'),('StoreManager','Quản lý chi nhánh'),('Cashier','Thu ngân')) x(name,description) LOOP
        INSERT INTO roles(id,store_id,name,description,is_system_role,created_at,updated_at)
        SELECT md5('demo-role:'||r.name)::uuid,NULL,r.name,r.description,TRUE,now(),now()
        WHERE NOT EXISTS (SELECT 1 FROM roles WHERE name=r.name AND store_id IS NULL);
    END LOOP;
    FOR b IN SELECT * FROM (VALUES
        (1,'CH01','Cửa Hàng Trung Tâm','123 Nguyễn Huệ, Quận 1, TP.HCM','02873000101'),
        (2,'CH02','Chi Nhánh Quận 3','45 Võ Văn Tần, Quận 3, TP.HCM','02873000102'),
        (3,'CH03','OraPos Thủ Đức','88 Võ Văn Ngân, Thủ Đức, TP.HCM','02873000103'),
        (4,'CH04','OraPos Đà Nẵng','120 Nguyễn Văn Linh, Hải Châu, Đà Nẵng','02367300104'),
        (5,'CH05','OraPos Hà Nội','65 Cầu Giấy, Cầu Giấy, Hà Nội','02473000105')
    ) x(number,code,name,address,phone) LOOP
        INSERT INTO stores(id,name,code,address,phone,timezone,currency_code,tax_code,receipt_header,receipt_footer,is_active,created_at,updated_at)
        VALUES(md5('demo-store:'||b.code)::uuid,b.name,b.code,b.address,b.phone,'Asia/Ho_Chi_Minh','VND',
            '031000000'||b.number,'ORAPOS DEMO — '||b.name,
            'Cảm ơn quý khách! Hóa đơn dữ liệu demo của '||b.code||'.',TRUE,now(),now())
        ON CONFLICT (code) DO NOTHING;
        SELECT id INTO store_uuid FROM stores WHERE code=b.code;
        FOR employee_number IN 0..CASE WHEN b.number=1 THEN 4 ELSE 3 END LOOP
            IF employee_number=0 THEN
                username_value := CASE WHEN b.number=1 THEN 'store_manager' ELSE 'manager'||lpad(b.number::text,2,'0') END;
                password_value := 'Manager@123';
                pin_value := CASE WHEN b.number=1 THEN '123456' ELSE (200000+b.number)::text END;
                SELECT id INTO role_uuid FROM roles WHERE name='StoreManager' AND store_id IS NULL ORDER BY created_at LIMIT 1;
            ELSIF employee_number=4 THEN
                username_value := 'owner'; password_value := 'Owner@123'; pin_value := '888888';
                SELECT id INTO role_uuid FROM roles WHERE name='Owner' AND store_id IS NULL ORDER BY created_at LIMIT 1;
            ELSE
                cashier_number := (b.number-1)*3+employee_number;
                username_value := 'cashier'||lpad(cashier_number::text,2,'0'); password_value := 'Cashier@123';
                pin_value := CASE WHEN cashier_number=1 THEN '654321' ELSE (300000+cashier_number)::text END;
                SELECT id INTO role_uuid FROM roles WHERE name='Cashier' AND store_id IS NULL ORDER BY created_at LIMIT 1;
            END IF;
            INSERT INTO employees(id,store_id,role_id,is_chain_owner,name,username,password_hash,pin_hash,pin_lookup_hash,
                failed_login_count,locked_until,is_active,created_at,updated_at,phone,email,hire_date,employment_type,hourly_wage)
            VALUES(md5('demo-employee:'||username_value)::uuid,store_uuid,role_uuid,username_value='owner',
                CASE WHEN username_value='owner' THEN 'Chủ chuỗi OraPos Demo'
                     WHEN employee_number=0 THEN 'Quản lý — '||b.name ELSE 'Thu ngân '||employee_number||' — '||b.name END,
                username_value,crypt(password_value,gen_salt('bf',10)),crypt(pin_value,gen_salt('bf',10)),
                encode(hmac(convert_to(pin_value,'UTF8'),convert_to(secret_value,'UTF8'),'sha256'),'hex'),
                0,NULL,TRUE,now(),now(),'090'||lpad((b.number*10+employee_number)::text,7,'0'),
                username_value||'@orapos-demo.local','2026-08-01','Full-time',CASE WHEN employee_number=4 THEN 0 WHEN employee_number=0 THEN 65000 ELSE 35000 END)
            ON CONFLICT (username) DO NOTHING;
            IF NOT EXISTS (SELECT 1 FROM employees WHERE username=username_value AND store_id=store_uuid AND role_id=role_uuid) THEN
                RAISE EXCEPTION 'Existing account % belongs to another branch/role; refusing to overwrite it',username_value;
            END IF;
        END LOOP;
    END LOOP;
END;
$bootstrap$;


DO $seed$
DECLARE
    v_store uuid;
    v_store2 uuid;
    v_owner uuid;
    v_manager uuid;
    v_cashier uuid;
    v_register uuid;
    v_register2 uuid;
    v_normal uuid;
    v_silver uuid;
    v_gold uuid;
    v_vip uuid;
    v_supplier uuid;
    v_customer uuid;
    v_customer2 uuid;
    v_customer3 uuid;
    v_promotion uuid;
    v_voucher uuid;
    v_order uuid;
    v_shift uuid;
    v_sku uuid;
    v_category uuid;
    v_i integer;
    v_j integer;
    v_day date;
    v_month integer;
    v_order_no integer;
    v_sku_code text;
    v_qty numeric(18,3);
    v_price numeric(18,2);
    v_tax numeric(18,2);
    v_subtotal numeric(18,2);
    v_discount numeric(18,2);
    v_total numeric(18,2);
    v_rate numeric(5,4);
    v_paid_at timestamptz;
    v_shift_by_day uuid;
    v_shift_store uuid;
    v_order_count integer := 0;
    v_product_count integer := 0;
    v_json jsonb;
    v_product_row record;
    v_category_row record;
BEGIN
    IF EXISTS(SELECT 1 FROM system_configs WHERE key='demo.dataset.version' AND value='2026.2' AND store_id IS NULL) THEN RETURN; END IF;
    -- Use the existing chain's primary store when it exists; otherwise create the known demo store.
    SELECT id INTO v_store FROM stores WHERE name = 'Cửa Hàng Trung Tâm' ORDER BY created_at LIMIT 1;
    IF v_store IS NULL THEN
        v_store := '10000000-0000-4000-8000-000000000001';
        INSERT INTO stores(id, name, code, address, phone, timezone, currency_code, tax_code,
                           receipt_header, receipt_footer, is_active, created_at, updated_at)
        VALUES (v_store, 'Cửa Hàng Trung Tâm', 'CH01',
                '123 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh', '0901234567',
                'Asia/Ho_Chi_Minh', 'VND', '0101234567',
                'CỬA HÀNG TIỆN LỢI - POS DEMO', 'Cảm ơn quý khách và hẹn gặp lại!', TRUE,
                '2026-08-20 09:00:00+07', '2026-08-20 09:00:00+07')
        ON CONFLICT (id) DO NOTHING;
    END IF;
    SELECT id INTO v_store2 FROM stores WHERE name = 'Chi Nhánh Quận 3' ORDER BY created_at LIMIT 1;
    IF v_store2 IS NULL THEN
        v_store2 := '10000000-0000-4000-8000-000000000002';
        INSERT INTO stores(id, name, code, address, phone, timezone, currency_code, tax_code,
                           receipt_header, receipt_footer, is_active, created_at, updated_at)
        VALUES (v_store2, 'Chi Nhánh Quận 3', 'CH02',
                '456 Lê Văn Sỹ, Quận 3, TP. Hồ Chí Minh', '0909876543',
                'Asia/Ho_Chi_Minh', 'VND', '0109876543',
                'CỬA HÀNG TIỆN LỢI - CHI NHÁNH Q3', 'Cảm ơn quý khách và hẹn gặp lại!', TRUE,
                '2026-08-20 09:00:00+07', '2026-08-20 09:00:00+07')
        ON CONFLICT (id) DO NOTHING;
    END IF;

    -- Re-resolve IDs after idempotent inserts; existing store codes/names remain authoritative.
    SELECT id INTO v_store FROM stores WHERE name = 'Cửa Hàng Trung Tâm' ORDER BY created_at LIMIT 1;
    SELECT id INTO v_store2 FROM stores WHERE name = 'Chi Nhánh Quận 3' ORDER BY created_at LIMIT 1;

    -- Accounts above use pgcrypto BCrypt and the API's PIN lookup secret.
    -- Do not duplicate existing global roles: nullable store_id unique indexes may allow that.
    INSERT INTO roles(id, store_id, name, description, is_system_role, created_at, updated_at)
    SELECT x.id::uuid, NULL, x.name, x.description, TRUE, '2026-08-20+07'::timestamptz, '2026-08-20+07'::timestamptz
    FROM (VALUES ('20000000-0000-4000-8000-000000000001','Owner','Chủ chuỗi - toàn quyền hệ thống'),
                 ('20000000-0000-4000-8000-000000000002','StoreManager','Quản lý cửa hàng'),
                 ('20000000-0000-4000-8000-000000000003','Cashier','Thu ngân POS')) x(id,name,description)
    WHERE NOT EXISTS (SELECT 1 FROM roles r WHERE r.store_id IS NULL AND r.name=x.name)
    ON CONFLICT DO NOTHING;

    SELECT id INTO v_owner FROM employees WHERE username = 'owner' LIMIT 1;
    SELECT id INTO v_manager FROM employees WHERE username = 'store_manager' LIMIT 1;
    SELECT id INTO v_cashier FROM employees WHERE username = 'cashier01' LIMIT 1;
    IF v_owner IS NULL OR v_manager IS NULL OR v_cashier IS NULL THEN
        RAISE EXCEPTION 'Default employees owner, store_manager, cashier01 are required. Run the standalone bootstrap at the start of this SQL file.';
    END IF;
    UPDATE employees SET phone=COALESCE(phone,'0901234567'),email=COALESCE(email,'owner@pos-demo.local'),
        employment_type=COALESCE(employment_type,'Full-time'),hire_date=COALESCE(hire_date,'2020-01-01'),
        hourly_wage=COALESCE(hourly_wage,0),updated_at='2026-08-20+07' WHERE id=v_owner;
    UPDATE employees SET phone=COALESCE(phone,'0901234568'),email=COALESCE(email,'manager@pos-demo.local'),
        employment_type=COALESCE(employment_type,'Full-time'),hire_date=COALESCE(hire_date,'2022-04-15'),
        hourly_wage=COALESCE(hourly_wage,65000),updated_at='2026-08-20+07' WHERE id=v_manager;
    UPDATE employees SET phone=COALESCE(phone,'0901234569'),email=COALESCE(email,'cashier@pos-demo.local'),
        employment_type=COALESCE(employment_type,'Full-time'),hire_date=COALESCE(hire_date,'2024-06-01'),
        hourly_wage=COALESCE(hourly_wage,35000),updated_at='2026-08-20+07' WHERE id=v_cashier;

    -- Complete current 24-resource / 65-permission RBAC catalog from SystemPermissions.cs.
    INSERT INTO resources(id,code,description)
    SELECT md5('seed-resource:'||x.code)::uuid,x.code,x.description
    FROM (VALUES
      ('stores','Store Management'),('roles','Role & Permission Management'),('employees','Employee Management'),
      ('categories','Category Management'),('products','Product Catalog Management'),('skus','SKU & Pricing Management'),
      ('inventory','Inventory & Stock Management'),('stock_in_vouchers','Stock In Voucher Management'),
      ('stock_takes','Stock Take & Count Management'),('suppliers','Supplier Management'),('shifts','Shift & Cash Reconciliation'),
      ('orders','Order & Sales Management'),('payments','Payment Processing'),('invoices','Invoice & Receipt Management'),
      ('customers','Customer & CRM Management'),('member_tiers','Member Tier Configuration'),('promotions','Promotions Management'),
      ('vouchers','Voucher Management'),('reports','Reports & Analytics'),('config','System & Store Configuration'),
      ('audit_logs','Audit Log Management'),
      ('store_layouts','Store Layout & Map Management'),('product_placements','Product Shelf Placement'),('picking_orders','Smart Picking Orders')
    ) x(code,description)
    ON CONFLICT (code) DO NOTHING;
    INSERT INTO permissions(id,resource_id,action,code,description)
    SELECT md5('seed-permission:'||x.code)::uuid,res.id,x.action,x.code,x.description
    FROM (VALUES
      ('stores','Read','stores:read','View store details and list'),('stores','Manage','stores:manage','Manage stores'),
      ('roles','Manage','roles:manage','Manage roles and permissions'),
      ('employees','Read','employees:read','View employee profiles'),('employees','Manage','employees:manage','Manage employee accounts'),('employees','LoginHistory','employees:login_history','View employee login history'),
      ('categories','Read','categories:read','View categories'),('categories','Manage','categories:manage','Manage categories'),
      ('products','Read','products:read','View product catalog'),('products','Manage','products:manage','Manage product catalog'),('products','Import','products:import','Import products from Excel'),
      ('skus','Read','skus:read','View SKUs and prices'),('skus','Manage','skus:manage','Manage SKUs and unit conversions'),('skus','PriceOverride','skus:price_override','Configure price lists'),
      ('inventory','Read','inventory:read','View stock and alerts'),('inventory','Dispose','inventory:dispose','Dispose stock'),
      ('stock_in_vouchers','Read','stock_in_vouchers:read','View receiving vouchers'),('stock_in_vouchers','Manage','stock_in_vouchers:manage','Manage receiving vouchers'),('stock_in_vouchers','Complete','stock_in_vouchers:complete','Complete stock receipts'),
      ('stock_takes','Manage','stock_takes:manage','Create and edit stock takes'),('stock_takes','Approve','stock_takes:approve','Approve stock takes'),
      ('suppliers','Read','suppliers:read','View suppliers'),('suppliers','Manage','suppliers:manage','Manage suppliers'),('suppliers','Pay','suppliers:pay','Record supplier payments'),
      ('shifts','ManageOwn','shifts:manage_own','Manage own shifts'),('shifts','Read','shifts:read','View shift history'),('shifts','AuditApprove','shifts:audit_approve','Approve cash audits'),
      ('orders','CreateOwn','orders:create_own','Create own orders'),('orders','ReadOwn','orders:read_own','Read own orders'),('orders','Read','orders:read','Read store orders'),('orders','CancelOwn','orders:cancel_own','Cancel own unpaid orders'),('orders','Cancel','orders:cancel','Cancel orders'),('orders','OverrideDiscount','orders:override_discount','Override order discounts'),('orders','Refund','orders:refund','Refund paid orders'),
      ('payments','CreateOwn','payments:create_own','Create own payments'),('payments','Read','payments:read','Read payments'),
      ('invoices','Read','invoices:read','View and print invoices'),
      ('customers','Read','customers:read','View customers'),('customers','Create','customers:create','Create customers'),('customers','Manage','customers:manage','Manage customer profiles'),('customers','LoyaltyAdjust','customers:loyalty_adjust','Adjust loyalty points'),
      ('member_tiers','Read','member_tiers:read','View member tiers'),('member_tiers','Manage','member_tiers:manage','Manage member tiers'),
      ('promotions','Read','promotions:read','View promotions'),('promotions','Manage','promotions:manage','Manage promotions'),
      ('vouchers','Read','vouchers:read','View vouchers'),('vouchers','ApplyOwn','vouchers:apply_own','Apply voucher at POS'),('vouchers','Manage','vouchers:manage','Manage vouchers'),
      ('reports','DashboardView','reports:dashboard_view','View dashboard'),('reports','RevenueView','reports:revenue_view','View revenue reports'),('reports','InventoryView','reports:inventory_view','View inventory reports'),('reports','ProfitView','reports:profit_view','View profit reports'),('reports','Export','reports:export','Export reports'),
      ('config','Read','config:read','Read configuration'),('config','ManageStore','config:manage_store','Manage store configuration'),('config','ManageGlobal','config:manage_global','Manage global configuration'),
      ('audit_logs','Read','audit_logs:read','View audit logs'),
      ('store_layouts','Read','store_layouts:read','View store layouts'),('store_layouts','Manage','store_layouts:manage','Edit store layouts'),('store_layouts','Approve','store_layouts:approve','Publish store layouts'),
      ('product_placements','Read','product_placements:read','View SKU locations'),('product_placements','Manage','product_placements:manage','Manage SKU locations'),
      ('picking_orders','Read','picking_orders:read','View picking tasks'),('picking_orders','CreateOwn','picking_orders:create_own','Create own picking tasks'),('picking_orders','ManageOwn','picking_orders:manage_own','Manage own picking tasks')
    ) x(resource_code,action,code,description)
    JOIN resources res ON res.code=x.resource_code
    ON CONFLICT (code) DO NOTHING;

    INSERT INTO pos_registers(id, store_id, name, code, is_active, created_at, updated_at)
    VALUES ('30000000-0000-4000-8000-000000000001', v_store, 'Quầy 01', 'POS-01', TRUE, '2026-08-20+07', '2026-08-20+07'),
           ('30000000-0000-4000-8000-000000000002', v_store, 'Quầy 02', 'POS-02', TRUE, '2026-08-20+07', '2026-08-20+07'),
           ('30000000-0000-4000-8000-000000000003', v_store2, 'Quầy 01', 'POS-01', TRUE, '2026-08-20+07', '2026-08-20+07')
    ON CONFLICT (store_id, code) DO NOTHING;
    SELECT id INTO v_register FROM pos_registers WHERE store_id = v_store ORDER BY code LIMIT 1;
    SELECT id INTO v_register2 FROM pos_registers WHERE store_id = v_store ORDER BY code DESC LIMIT 1;

    -- Four loyalty tiers (the same thresholds/rates as the application seeder).
    INSERT INTO member_tiers(id,name,min_spending,point_rate,discount_rate,point_redemption_rate,display_color)
    VALUES ('40000000-0000-4000-8000-000000000001','Normal',0,0.0100,0.0000,1000,'#808080'),
           ('40000000-0000-4000-8000-000000000002','Silver',5000000,0.0150,0.0200,1000,'#C0C0C0'),
           ('40000000-0000-4000-8000-000000000003','Gold',15000000,0.0200,0.0500,1000,'#FFD700'),
           ('40000000-0000-4000-8000-000000000004','VIP',30000000,0.0300,0.1000,1000,'#9400D3')
    ON CONFLICT (name) DO NOTHING;
    SELECT id INTO v_normal FROM member_tiers WHERE name='Normal';
    SELECT id INTO v_silver FROM member_tiers WHERE name='Silver';
    SELECT id INTO v_gold FROM member_tiers WHERE name='Gold';
    SELECT id INTO v_vip FROM member_tiers WHERE name='VIP';

    -- Suppliers and customer master records.
    INSERT INTO suppliers(id,name,tax_code,contact_name,phone,email,address,credit_terms,is_active,created_at)
    VALUES ('50000000-0000-4000-8000-000000000001','Công ty TNHH Phân phối Hàng tiêu dùng Sài Gòn','0312345678','Nguyễn Thanh Tâm','02838220001','sales@sgconsumer.example','Quận Bình Thạnh, TP. Hồ Chí Minh','Thanh toán công nợ 15 ngày',TRUE,'2026-08-25+07'),
           ('50000000-0000-4000-8000-000000000002','Công ty Thực phẩm và Đồ uống Miền Nam','0309876543','Lê Minh Phương','02838220002','donhang@southfood.example','Quận Tân Bình, TP. Hồ Chí Minh','Thanh toán công nợ 30 ngày',TRUE,'2026-08-25+07'),
           ('50000000-0000-4000-8000-000000000003','Nhà phân phối Hóa mỹ phẩm Việt','0311122233','Trần Quốc Huy','02838220003','npp@vietcare.example','TP. Thủ Đức, TP. Hồ Chí Minh','Thanh toán chuyển khoản',TRUE,'2026-08-25+07')
    ON CONFLICT (id) DO NOTHING;
    SELECT id INTO v_supplier FROM suppliers WHERE id='50000000-0000-4000-8000-000000000001';

    INSERT INTO customers(id,member_tier_id,name,phone,email,barcode,total_spending,is_active,created_at)
    VALUES ('60000000-0000-4000-8000-000000000001',v_gold,'Nguyễn Thị Minh Châu','0908000001','chau.nguyen@example.com','CUS00000001',18450000,TRUE,'2026-08-25+07'),
           ('60000000-0000-4000-8000-000000000002',v_silver,'Trần Hoàng Nam','0908000002','nam.tran@example.com','CUS00000002',7450000,TRUE,'2026-08-26+07'),
           ('60000000-0000-4000-8000-000000000003',v_normal,'Lê Ngọc Mai','0908000003','mai.le@example.com','CUS00000003',1250000,TRUE,'2026-08-27+07'),
           ('60000000-0000-4000-8000-000000000004',v_vip,'Phạm Gia Hân','0908000004','han.pham@example.com','CUS00000004',36500000,TRUE,'2026-08-28+07'),
           ('60000000-0000-4000-8000-000000000005',v_normal,'Khách lẻ đăng ký POS','0908000005',NULL,'CUS00000005',0,TRUE,'2026-08-29+07')
    ON CONFLICT (phone) DO NOTHING;
    SELECT id INTO v_customer FROM customers WHERE phone='0908000001';
    SELECT id INTO v_customer2 FROM customers WHERE phone='0908000002';
    SELECT id INTO v_customer3 FROM customers WHERE phone='0908000003';
    INSERT INTO loyalty_accounts(id,customer_id,points_balance,last_updated)
    SELECT md5('seed-loyalty:'||c.id::text)::uuid,c.id,0,'2026-08-25+07'::timestamptz
    FROM customers c WHERE c.phone LIKE '090800000%'
    ON CONFLICT (customer_id) DO NOTHING;

    -- Imported 380-product catalog payload. Each source SKU and its source attributes are kept.
    v_json := $products$
    [{"name":"Lốc 4 hộp sữa tươi tiệt trùng hương dâu Vinamilk 110ml","category":"Sữa các loại","unit":"Gói 4","sku":"10010484G4","barcode":"8934673563321","cost":"17500","price":"21900","tax":"8","opening":"48","minimum":"20","lot":"LOT-SUA-001","expiry":"2027-09-30","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10010484-20241117103123.jpg","attributes":null},{"name":"Sữa Đặc Có Đường Ông Thọ Đỏ Tuýp 165g","category":"Sữa các loại","unit":"Hộp","sku":"10141113HOP","barcode":"8934673200325","cost":"18000","price":"22500","tax":"8","opening":"96","minimum":"20","lot":"LOT-SUA-002","expiry":"2027-09-30","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427179787510141113-hop-sua-dac-cu-duong-eng-tho-do-tuyp-165g-og.jpg","attributes":null},{"name":"Sữa chua uống Meiji dâu tây vỉ 4 hộp x 100ml","category":"Sữa các loại","unit":"Gói 4","sku":"10638796G4","barcode":"8850329536238","cost":"31600","price":"39500","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-003","expiry":"2027-03-31","brand":"MEIJI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428205701810638796-g4-bot-mo-chuyon-dung-cho-bonh-mo-meizan-gui-1kg-og.jpg","attributes":null},{"name":"Lốc 4 chai sữa chua uống có đường Probi Vinamilk 130ml","category":"Sữa các loại","unit":"Gói 4","sku":"10005485G4","barcode":"8934673304528","cost":"30800","price":"38500","tax":"8","opening":"72","minimum":"20","lot":"LOT-SUA-004","expiry":"2027-07-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2024/07/blockwarp_probi_cd_130ml_0001-shadow-20240717072137.png","attributes":null},{"name":"Lốc 6 chai sữa chua uống đào tiên Fristi 80ml","category":"Sữa các loại","unit":"Gói 6","sku":"10170365G6","barcode":"8934841902839","cost":"20400","price":"25500","tax":"8","opening":"48","minimum":"20","lot":"LOT-SUA-005","expiry":"2027-09-30","brand":"FRISTI","image":"https://s3-hcmc02.higiocloud.vn/images/2026/03/fristi-80-dao-20260330094312.png","attributes":null},{"name":"Sữa chua ăn Vinamilk Love Yogurt Green Farm ít đường hộp 100g","category":"Sữa các loại","unit":"Hộp","sku":"10195211HOP","barcode":"8934673500548","cost":"6600","price":"8200","tax":"8","opening":"48","minimum":"20","lot":"LOT-SUA-006","expiry":"2027-07-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10195211-1--20241117102537.jpg","attributes":null},{"name":"Sữa tiệt trùng tự nhiên Dalatmilk 220ml","category":"Sữa các loại","unit":"Gói","sku":"10194798G1","barcode":"8938503131957","cost":"7600","price":"9500","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-007","expiry":"2027-07-31","brand":"ĐÀ LẠT MILK","image":"","attributes":null},{"name":"Sữa tiệt trùng Vinamilk có đường túi 220ml","category":"Sữa các loại","unit":"Gói","sku":"10005401G1","barcode":"8934673101073","cost":"6600","price":"8200","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-008","expiry":"2027-07-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2025/05/sdd_coduong_front-20250514030849.jpg","attributes":null},{"name":"Lốc 4 hộp sữa chua ăn Meiji nguyên chất 90g","category":"Sữa các loại","unit":"Gói 4","sku":"10170151G4","barcode":"8850329527632","cost":"37200","price":"46500","tax":"8","opening":"96","minimum":"20","lot":"LOT-SUA-009","expiry":"2027-03-31","brand":"MEIJI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/meiji-sca-nguyen-chat-90g_b39a57f0-b97b-4d4b-91b5-7bd74526f95d-og.png","attributes":null},{"name":"Sữa chua uống men sống ít đường Probi Vinamilk lốc 5 chai x 65ml","category":"Sữa các loại","unit":"Gói 5","sku":"10005469G5","barcode":"8934673303507","cost":"17800","price":"22200","tax":"8","opening":"96","minimum":"20","lot":"LOT-SUA-010","expiry":"2027-05-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2024/07/blockwarp_probi_id_65ml_0001-20240717071924.png","attributes":null},{"name":"Lốc 4 hộp sữa tươi tiệt trùng có đường Dalat Milk 110ml","category":"Sữa các loại","unit":"Gói 4","sku":"10170469G4","barcode":"8938503131827","cost":"20000","price":"25000","tax":"8","opening":"40","minimum":"20","lot":"LOT-SUA-011","expiry":"2027-05-31","brand":"ĐÀ LẠT MILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/loc-4-hop-sua-tuoi-tiet-trung-co-duong-dalat-milk-110ml_8f3f43a2-eba3-49a9-ba55-0acc9577d297-og.jpg","attributes":null},{"name":"Sữa chua hoa quả Hoff vị chuối vỉ 4 hộp 55g","category":"Sữa các loại","unit":"Gói 4","sku":"10170425G4","barcode":"8936076550731","cost":"38100","price":"47600","tax":"8","opening":"120","minimum":"20","lot":"LOT-SUA-012","expiry":"2027-09-30","brand":"HOFF","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-chua-hoa-qua-hoff-vi-chuoi-vi-4-hop-55g_479d1851-e8b9-4707-a28a-46a782413797-og.jpg","attributes":null},{"name":"Lốc 4 hộp sữa TH true vị tự nhiên Milk Gold 180ml","category":"Sữa các loại","unit":"Gói 4","sku":"10196822G4","barcode":"8935217401918","cost":"58200","price":"72800","tax":"8","opening":"72","minimum":"20","lot":"LOT-SUA-013","expiry":"2027-05-31","brand":"TH MILK","image":"","attributes":null},{"name":"Sữa tiệt trùng ít đường Vinamilk gói  220ml","category":"Sữa các loại","unit":"Gói","sku":"10406968G1","barcode":"8934673132343","cost":"6600","price":"8200","tax":"8","opening":"120","minimum":"20","lot":"LOT-SUA-014","expiry":"2027-09-30","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2025/05/sdd_itduong_front-20250514030950.jpg","attributes":null},{"name":"Sữa chua uống thanh trùng Topkid TH MILK hương vani 60g","category":"Sữa các loại","unit":"Gói","sku":"10229362G1","barcode":"8935217416011","cost":"5700","price":"7100","tax":"8","opening":"120","minimum":"20","lot":"LOT-SUA-015","expiry":"2027-09-30","brand":"TH MILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/12987716501534-og.jpg","attributes":null},{"name":"Lốc 4 hộp sữa tươi tiệt trùng ít đường Vinamilk Green Farm 110ml","category":"Sữa các loại","unit":"Gói 4","sku":"10170496G4","barcode":"8934673100441","cost":"24200","price":"30300","tax":"8","opening":"72","minimum":"20","lot":"LOT-SUA-016","expiry":"2027-03-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427179578410170496-g4-loc-4-hop-sua-tuoi-tiet-trung-ot-duong-vinamilk-green-farm-110ml-og.jpg","attributes":null},{"name":"Sữa chua uống men sống Vinamilk Probi hương việt quất lốc 4 chai x 130ml","category":"Sữa các loại","unit":"Gói 4","sku":"10625998G4","barcode":"8934673320580","cost":"30800","price":"38500","tax":"8","opening":"40","minimum":"20","lot":"LOT-SUA-017","expiry":"2027-07-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2025/05/hu-probi_cam-vq_0017-20250509024729.png","attributes":null},{"name":"Sữa chua Hy Lạp Farmers Union không lactose 500g","category":"Sữa các loại","unit":"Hộp","sku":"10170361HOP","barcode":"9300658409066","cost":"123600","price":"154500","tax":"8","opening":"48","minimum":"20","lot":"LOT-SUA-018","expiry":"2027-09-30","brand":"FAMERS UNION","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-chua-hy-lap-farmers-union-khong-lactose-500g.jpg","attributes":null},{"name":"Lốc 4 hộp sữa tươi tiệt trùng có đường Vinamilk Green Farm 180ml","category":"Sữa các loại","unit":"Gói 4","sku":"10170495G4","barcode":"8934673100427","cost":"35800","price":"44700","tax":"8","opening":"120","minimum":"20","lot":"LOT-SUA-019","expiry":"2027-05-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427179648710170495-g4-loc-4-hop-sua-tuoi-tiet-trung-cu-duong-vinamilk-green-farm-180ml-og.jpg","attributes":null},{"name":"Sữa tươi tiệt trùng DALATMILK ít đường 220ml","category":"Sữa các loại","unit":"Gói","sku":"10170470G1","barcode":"8938503131933","cost":"7600","price":"9500","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-020","expiry":"2027-07-31","brand":"ĐÀ LẠT MILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428485483310170470-g1--troi-coy-say-dann-food-gui-70g-og.jpg","attributes":null},{"name":"Sữa tiệt trùng Binggrae vị chuối lốc 6 hộp x 200ml","category":"Sữa các loại","unit":"Gói 6","sku":"10405641G6","barcode":"769828221607","cost":"98400","price":"123000","tax":"8","opening":"72","minimum":"20","lot":"LOT-SUA-021","expiry":"2027-07-31","brand":"BINGGRAE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-tiet-trung-binggrae-vi-chuoi-loc-6-hop-x-200ml_50ee68fa-f7a4-456a-9220-0e94e0ea31a7-og.jpg","attributes":null},{"name":"Sữa tươi tiệt trùng TH True Milk ít đường 110ml","category":"Sữa các loại","unit":"Gói 4","sku":"10010607G4","barcode":"8935217400300","cost":"21400","price":"26700","tax":"8","opening":"72","minimum":"20","lot":"LOT-SUA-022","expiry":"2027-07-31","brand":"TH MILK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427310385310010607-g4-loc-4-hop-sua-tuoi-tiet-trung-th-true-milk-ot-duong-180ml-og.jpg","attributes":null},{"name":"Lốc 6 chai sữa chua uống Vinamilk Susu hương cam 80ml","category":"Sữa các loại","unit":"Gói 6","sku":"10010495G6","barcode":"8934673300483","cost":"20800","price":"26000","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-023","expiry":"2027-09-30","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10010495-20230810015905.jpg","attributes":null},{"name":"Lốc 4 hộp sữa tươi tiệt trùng Vinamilk có đường 180ml","category":"Sữa các loại","unit":"Gói 4","sku":"10010488G4","barcode":"8934673562348","cost":"27100","price":"33900","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-024","expiry":"2027-07-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10010488-20241117103006.jpg","attributes":null},{"name":"Sữa tươi thanh trùng Mộc Châu có đường chai 880ml","category":"Sữa các loại","unit":"Chai","sku":"10005238CHA","barcode":"8936012060454","cost":"33200","price":"41500","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-025","expiry":"2027-05-31","brand":"MỘC CHÂU","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-tuoi-thanh-trung-moc-chau-co-duong-chai-880ml_6625a2d2-8402-427e-b54a-6bc52fe31e85-og.jpg","attributes":null},{"name":"Sữa chua uống Vinamilk  Probi đường 400ml","category":"Sữa các loại","unit":"Chai","sku":"10235837CHA","barcode":"8934673314572","cost":"19600","price":"24500","tax":"8","opening":"40","minimum":"20","lot":"LOT-SUA-026","expiry":"2027-05-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2025/04/new-probi-chai-400ml_cd-3-20250425025137.png","attributes":null},{"name":"Sữa chua ăn vị mật ong Farmers Union Greek Style Lốc 2 hộp x 140g","category":"Sữa các loại","unit":"Gói 2","sku":"10623202G2","barcode":"9300658407499","cost":"72000","price":"90000","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-027","expiry":"2027-03-31","brand":"GREEK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-chua-an-vi-mat-ong-farmers-union-greek-style-loc-2-hop-x-140g_e3e75036-60ad-497d-b0f1-b565ebb4625b-og.jpg","attributes":null},{"name":"Sữa chua uống lên vị vị dâu Kun lốc 4 hộp x 180ml","category":"Sữa các loại","unit":"Gói 4","sku":"10005385G4","barcode":"8936025771279","cost":"24800","price":"31000","tax":"8","opening":"120","minimum":"20","lot":"LOT-SUA-028","expiry":"2027-05-31","brand":"KUN","image":"https://s3-hcmc02.higiocloud.vn/images/2025/03/scu_lm_loc_dau_180ml-20250313223334.jpg","attributes":null},{"name":"Sữa tươi tiệt trùng Cô gái Hà Lan không đường túi 180ml","category":"Sữa các loại","unit":"Gói","sku":"10005425G1","barcode":"8934841901955","cost":"5800","price":"7200","tax":"8","opening":"48","minimum":"20","lot":"LOT-SUA-029","expiry":"2027-05-31","brand":"DUTCH LADY","image":"https://s3-hcmc02.higiocloud.vn/images/2026/03/khong-duong-goi-180-20260330091052.png","attributes":null},{"name":"Sữa trái cây KUN vị cam lốc 4 hộp x 180ml","category":"Sữa các loại","unit":"Gói 4","sku":"10606736G4","barcode":"8936025773006","cost":"24700","price":"30900","tax":"8","opening":"120","minimum":"20","lot":"LOT-SUA-030","expiry":"2027-09-30","brand":"KUN","image":"https://s3-hcmc02.higiocloud.vn/images/2025/07/4-20250718094628.png","attributes":null},{"name":"Sữa tiệt trùng canxi MeaDow Fresh hộp 200g","category":"Sữa các loại","unit":"Gói 3","sku":"10602916G3","barcode":"9415522002578","cost":"34400","price":"43000","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-031","expiry":"2027-07-31","brand":"MEADOW FRESH","image":"https://s3-hcmc02.higiocloud.vn/images/2023/05/canxi-200ml-block-3-20230526085614.png","attributes":null},{"name":"Sữa tươi tiệt trùng Meiji không Lactose 946ml","category":"Sữa các loại","unit":"Gói","sku":"10196814G1","barcode":"8850329003624","cost":"73600","price":"92000","tax":"8","opening":"40","minimum":"20","lot":"LOT-SUA-032","expiry":"2027-05-31","brand":"MEIJI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/nolactobe_40a4a5ff37ba47108067cc661d358e7e-20230404064142.png","attributes":null},{"name":"Sữa đặc có đường Ông Thọ đỏ lon 380g","category":"Sữa các loại","unit":"Hộp","sku":"10010459HOP","barcode":"8934673312509","cost":"23100","price":"28900","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-033","expiry":"2027-05-31","brand":"ÔNG THỌ","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10010459-20230912100123.jpeg","attributes":null},{"name":"Creamer đặc sữa pha chế Nutimilk hộp 380g","category":"Sữa các loại","unit":"Hộp","sku":"10141580HOP","barcode":"8935049015086","cost":"17100","price":"21400","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-034","expiry":"2027-05-31","brand":"NUTIFOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2024/10/nutimilk-creamer-dặc-sữa-pha-chế-380gt24-20241024151528.jpg","attributes":null},{"name":"Sữa đặc Tài Lộc Vinamilk 380g","category":"Sữa các loại","unit":"Hộp","sku":"10142082HOP","barcode":"8934673230155","cost":"14400","price":"18000","tax":"8","opening":"60","minimum":"20","lot":"LOT-SUA-035","expiry":"2027-03-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/vinamilk-sua-dac-tai-loc-380g-t48-20230727064829.png","attributes":null},{"name":"Bột giặt Omo ngất ngây hồng 2,6kg","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10617635G1","barcode":"8934868135104","cost":"117400","price":"146800","tax":"8","opening":"60","minimum":"10","lot":"LOT-HP-036","expiry":"2029-05-31","brand":"OMO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/8934868169468-20230424093927.png","attributes":null},{"name":"Xịt côn trùng Jumpo Vape hương lài chai 600ml","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10020111CHA","barcode":"8934732201959","cost":"58400","price":"73000","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-037","expiry":"2028-12-31","brand":"JUMBO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10020111-20230912032746.jpeg","attributes":null},{"name":"Bình xịt côn trùng Jumbo Vape hương cam chanh dạng chai 600ml","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10020110CHA","barcode":"8934732201911","cost":"58400","price":"73000","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-038","expiry":"2028-06-30","brand":"JUMBO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10020110-20230912033358.jpeg","attributes":null},{"name":"Nước lau bếp Suzy chai 500ml","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10314242CHA","barcode":"8936069600351","cost":"24600","price":"30800","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-039","expiry":"2028-12-31","brand":"SUZY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/nuoc-lau-bep-suzy-chai-500ml.jpg","attributes":null},{"name":"Nước lau sàn Sunlight tinh dầu thảo mộc sả chanh túi 3.4kg","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10170664G1","barcode":"8934868158646","cost":"54400","price":"68000","tax":"8","opening":"60","minimum":"10","lot":"LOT-HP-040","expiry":"2028-06-30","brand":"SUNLIGHT","image":"","attributes":null},{"name":"Tẩy nhà tắm siêu sạch Gift chai 900ml","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10019675CHA","barcode":"8936013253039","cost":"28300","price":"35400","tax":"8","opening":"60","minimum":"10","lot":"LOT-HP-041","expiry":"2028-12-31","brand":"GIFT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/06/nuoc-tay-rua-phong-tam-sieu-sach-gift-900ml-20230622082036.jpg","attributes":null},{"name":"Bình xịt ruồi, muỗi Á Jet Blue chai 600ml","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10162293CHA","barcode":"8936013257112","cost":"54700","price":"68400","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-042","expiry":"2028-06-30","brand":"ARS","image":"https://s3-hcmc02.higiocloud.vn/images/2023/06/ars-binh-xit-ruoi-muoi-jet-blue-s-600ml_33a04fd9-a606-4f31-8ff6-eead7d235b-20230613035306.jpg","attributes":null},{"name":"Nước rửa chén Sunlight trà xanh chai 750g","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10622313CHA","barcode":"8934868141464","cost":"28800","price":"36000","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-043","expiry":"2028-12-31","brand":"SUNLIGHT","image":"https://s3-hcmc02.higiocloud.vn/images/2024/10/8934868182573_1-20241022074233.jpg","attributes":null},{"name":"Nước giặt Ariel  hương hoa oải hương túi 3.2kg","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10170510G1","barcode":"4987176082985","cost":"143900","price":"179900","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-044","expiry":"2028-12-31","brand":"ARIEL","image":"https://s3-hcmc02.higiocloud.vn/images/2024/12/10170510-1--20241204103658.jpg","attributes":null},{"name":"Nước giặt Ariel sạch nhanh túi 4.1kg","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10170504G1","barcode":"4987176085849","cost":"216000","price":"270000","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-045","expiry":"2028-12-31","brand":"ARIEL","image":"https://s3-hcmc02.higiocloud.vn/images/2023/10/ariel-4-1kg-nang-som-20231025063705.png","attributes":null},{"name":"Nước rửa chén bát Sunlight thiên nhiên muối khoáng và lô hội chai 750g","category":"Hóa Phẩm - Tẩy rửa","unit":"Chai","sku":"10622318CHA","barcode":"8934868141419","cost":"28800","price":"36000","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-046","expiry":"2028-06-30","brand":"SUNLIGHT","image":"https://s3-hcmc02.higiocloud.vn/images/2024/10/8934868182634_1-20241022030333.png","attributes":null},{"name":"Nước xả vải Downy hương nắng mai túi 3 lít","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10160010G1","barcode":"4902430918121","cost":"151200","price":"189000","tax":"8","opening":"30","minimum":"10","lot":"LOT-HP-047","expiry":"2028-12-31","brand":"DOWNY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/4902430918121.jpeg","attributes":null},{"name":"Nước giặt hương nước hoa Surf túi 3,1kg","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10160963G1","barcode":"8934868146995","cost":"114700","price":"143400","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-048","expiry":"2028-06-30","brand":"SURF","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/8934868159230_1-20230425041610.png","attributes":null},{"name":"Nước xả Downy hương oải hương túi 3L","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10170508G1","barcode":"4987176077967","cost":"203200","price":"254000","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-049","expiry":"2028-12-31","brand":"DOWNY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/4987176077967.jpeg","attributes":null},{"name":"Nước giặt cửa trước đam mê Ariel gói 3,05kg","category":"Hóa Phẩm - Tẩy rửa","unit":"Gói","sku":"10162261G1","barcode":"4987176044730","cost":"143900","price":"179900","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-050","expiry":"2029-05-31","brand":"ARIEL","image":"https://s3-hcmc02.higiocloud.vn/images/2024/12/10162261-20241204103913.jpg","attributes":null},{"name":"Xịt khử mùi hương nước hoa Charming Enchanteur 150ml","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10018900CHA","barcode":"8992856897960","cost":"86400","price":"108000","tax":"8","opening":"60","minimum":"10","lot":"LOT-HP-051","expiry":"2029-05-31","brand":"ENCHANTEUR","image":"https://s3-hcmc02.higiocloud.vn/images/2023/11/10018900-enchanteur-xit-khu-mui-charming-150ml-20231101032646.jpg","attributes":null},{"name":"Tẩy tế bào chết mặt cà phê Đắk Lắk Cocoon 150ml","category":"Chăm Sóc Cá Nhân","unit":"Tuýp","sku":"10170960TUY","barcode":"8936104220780","cost":"129600","price":"162000","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-052","expiry":"2028-06-30","brand":"COCOON","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/cocoon-tdc-mat-ca-phe-dak-lak-150ml-20230727063736.png","attributes":null},{"name":"Lăn khử mùi X-men For Boss Perfumed Fragrance No.9 50ml","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10018752CHA","barcode":"8935136874206","cost":"65100","price":"81400","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-053","expiry":"2029-05-31","brand":"X-MEN","image":"https://s3-hcmc02.higiocloud.vn/images/2025/02/10018752-lan-xm4b-intense-48h-20250225162601.png","attributes":null},{"name":"Gel tẩy da chết trà xanh Benew Green Tea Whitening Natural Herb Peeling Gel 120ml","category":"Chăm Sóc Cá Nhân","unit":"Tuýp","sku":"10316566TUY","barcode":"8809511190543","cost":"90400","price":"113000","tax":"8","opening":"30","minimum":"10","lot":"LOT-HP-054","expiry":"2028-06-30","brand":"BENEW","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428568306110316566-tuy-sua-rua-mat-tinh-chat-mam-gao-benew-100ml-og.jpg","attributes":null},{"name":"Dầu gội Sạch gàu Clear Hoa Anh Đào Băng Lạnh 630g","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10628549CHA","barcode":"8934868142638","cost":"161600","price":"202000","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-055","expiry":"2028-06-30","brand":"CLEAR","image":"https://s3-hcmc02.higiocloud.vn/images/2025/01/8934868153818_1-20250121151414.png","attributes":null},{"name":"Miếng dán lột mụn mũi Biore hộp 4 miếng","category":"Chăm Sóc Cá Nhân","unit":"Hộp","sku":"10016367HOP","barcode":"8934681615531","cost":"23600","price":"29500","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-056","expiry":"2028-12-31","brand":"BIORE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9606865715230-og.jpg","attributes":null},{"name":"Dầu gội nam Clear Men sạch sâu trị gàu ngứa vi khuẩn 630g","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10601177CHA","barcode":"8934868132776","cost":"136700","price":"170900","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-057","expiry":"2029-05-31","brand":"CLEAR","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10601177-20230811104607.png","attributes":null},{"name":"Dầu xả Tresemme ngăn ngừa tóc gãy rụng Salon Rebon chai 620g","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10161327CHA","barcode":"8934868146674","cost":"194400","price":"243000","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-058","expiry":"2028-06-30","brand":"TRESEMMÉ","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10161327-20230811104208.png","attributes":null},{"name":"Kem ủ dành cho tóc phục hồi Loreal 200ml","category":"Chăm Sóc Cá Nhân","unit":"Hộp","sku":"10016951HOP","barcode":"8991380038108","cost":"110000","price":"137500","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-059","expiry":"2028-12-31","brand":"LOREAL","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10016951-20230926080220.png","attributes":null},{"name":"Xịt ngăn mùi Silver Protect Nivea Men 150ml","category":"Chăm Sóc Cá Nhân","unit":"Cái","sku":"10018700CAI","barcode":"4005808302598","cost":"92000","price":"115000","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-060","expiry":"2028-12-31","brand":"NIVEA","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10018700-20230926095427.png","attributes":null},{"name":"Sữa tắm Tesori hương hoa hồng đỏ 500ml","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10600450CHA","barcode":"8008970008783","cost":"239200","price":"299000","tax":"8","opening":"30","minimum":"10","lot":"LOT-HP-061","expiry":"2029-05-31","brand":"TESORI D'ORIENTE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-tam-tesori-huong-hoa-hong-do-500ml-20221014063341-og.jpeg","attributes":null},{"name":"Sữa rửa mặt Dabo tinh chất trà xanh 180ml","category":"Chăm Sóc Cá Nhân","unit":"Hộp","sku":"10017556HOP","barcode":"8809107359774","cost":"88800","price":"111000","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-062","expiry":"2028-12-31","brand":"DABO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-rua-mat-dabo-tinh-chat-tra-xanh-180ml.jpg","attributes":null},{"name":"Dầu gội hương gỗ Clear Men 600g","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10171172CHA","barcode":"8934868166696","cost":"171200","price":"214000","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-063","expiry":"2029-05-31","brand":"CLEAR","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/8934868166696_1-20230731035900.png","attributes":null},{"name":"Nước rửa tay sạch khuẩn Dr. Clean hương táo chai 500ml","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10017463CHA","barcode":"8936063370380","cost":"43100","price":"53900","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-064","expiry":"2029-05-31","brand":"DR CLEAN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/nuoc-rua-tay-dr-clean_11zon-20230822080933.jpeg","attributes":null},{"name":"Dầu xả bưởi Cocoon 310ml","category":"Chăm Sóc Cá Nhân","unit":"Chai","sku":"10170964CHA","barcode":"8936104223026","cost":"153600","price":"192000","tax":"8","opening":"60","minimum":"10","lot":"LOT-HP-065","expiry":"2028-06-30","brand":"COCOON","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/cocoon-dau-xa-buoi-310ml-20230727063718.png","attributes":null},{"name":"Bánh cuộn kem sữa chua việt quất Tipo 180g","category":"Bánh Kẹo","unit":"Hộp","sku":"10195916HOP","barcode":"8934760210176","cost":"26100","price":"32600","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-066","expiry":"2027-11-30","brand":"TIPO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/tipo-banh-cuon-kem-s_f87319e6-4d66-4627-b1de-0d266497ee16-og.chua việt quất 180g","attributes":null},{"name":"Bánh kem sô cô la Hello Panda Meiji hộp 500g","category":"Bánh Kẹo","unit":"Hộp","sku":"10013658HOP","barcode":"8888077102023","cost":"19600","price":"24500","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-067","expiry":"2027-09-30","brand":"HELLO PANDA","image":"https://s3-hcmc02.higiocloud.vn/images/2022/hello-panda-banh-gau-nhan-kem-scl-50g_ec1e6aa1-5a51-430e-a31e-272594f85e59-og.jpg","attributes":null},{"name":"Snack que nhân phô mai Akiko 160g","category":"Bánh Kẹo","unit":"Gói","sku":"10639588G1","barcode":"8934803046090","cost":"17900","price":"22400","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-068","expiry":"2027-11-30","brand":"OISHI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10639588-min-20230915101804.png","attributes":null},{"name":"Bánh que Yan Yan vị dâu 50g","category":"Bánh Kẹo","unit":"Cái","sku":"10013657CAI","barcode":"8888077101125","cost":"20700","price":"25900","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-069","expiry":"2027-09-30","brand":"YAN YAN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/banh-que-yan-yan-vi-dau-50-20230815050229.jpg","attributes":null},{"name":"Kẹo gum không đường hương Chanh Bạc Hà Xylitol hộp 145g","category":"Bánh Kẹo","unit":"Hộp","sku":"10014529HOP","barcode":"8934677000358","cost":"50300","price":"62900","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-070","expiry":"2027-09-30","brand":"XYLITOL","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10014529-20230928085852.png","attributes":null},{"name":"Kẹo Socola Ferrero Rocher 375g","category":"Bánh Kẹo","unit":"Hộp","sku":"10015253HOP","barcode":"8000500032237","cost":"388800","price":"486000","tax":"8","opening":"60","minimum":"15","lot":"LOT-BK-071","expiry":"2028-04-30","brand":"FERRERO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/keo-socola-ferrero-rocher-375g.jpg","attributes":null},{"name":"Bánh quy kem dâu Oreo gói 133g","category":"Bánh Kẹo","unit":"Cái","sku":"10014787CAI","barcode":"7622300136055","cost":"11100","price":"13900","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-072","expiry":"2028-04-30","brand":"OREO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/12/10014787-20231213073557.png","attributes":null},{"name":"Bánh Gullon ăn kiêng không đường nhiều chất xơ 170g","category":"Bánh Kẹo","unit":"Gói","sku":"10013682G1","barcode":"8410376009392","cost":"57600","price":"72000","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-073","expiry":"2027-09-30","brand":"GULLON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-gullon-an-kieng-khong-duong-nhieu-chat-xo-170g.jpg","attributes":null},{"name":"Bánh cookies OREO gói  65g","category":"Bánh Kẹo","unit":"Gói","sku":"10616350G1","barcode":"4547894660041","cost":"38000","price":"47500","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-074","expiry":"2028-01-31","brand":"OREO","image":"","attributes":null},{"name":"Kẹo dẻo LOT 100 tổng hợp 320g","category":"Bánh Kẹo","unit":"Gói","sku":"10014648G1","barcode":"9556296311777","cost":"74200","price":"92700","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-075","expiry":"2028-01-31","brand":"LOT 100","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10014648-min-20230915064439.png","attributes":null},{"name":"Kẹo dẻo Goldbears Haribo gói 80g","category":"Bánh Kẹo","unit":"Gói","sku":"10014412G1","barcode":"4001686301555","cost":"22800","price":"28500","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-076","expiry":"2028-04-30","brand":"HARIBO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428406344410014412-g1-keo-troi-coy-starmix-gui-80g-og.jpg","attributes":null},{"name":"Kẹo cà phê Coffeeshot Kopiko gói 150g","category":"Bánh Kẹo","unit":"Gói","sku":"10014464G1","barcode":"8996001320051","cost":"13600","price":"17000","tax":"8","opening":"30","minimum":"15","lot":"LOT-BK-077","expiry":"2027-11-30","brand":"KOPIKO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428260232310014464-g1-bang-ve-sinh-siou-ban-dom-kotex-35cm-x-8-mieng-og.jpg","attributes":null},{"name":"Ngũ Cốc Nestlé Milo Bar 23.5g","category":"Bánh Kẹo","unit":"Cái","sku":"10613670CAI","barcode":"5900020029348","cost":"12700","price":"15900","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-078","expiry":"2027-11-30","brand":"NESTLE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ngu-coc-nestle-milo-bar-23-20221014063052-og.5g","attributes":null},{"name":"Kẹo ngậm Doublemin hương Spearmint tuýp 23,8g","category":"Bánh Kẹo","unit":"Tuýp","sku":"10014552TUY","barcode":"8997018480790","cost":"21600","price":"27000","tax":"8","opening":"60","minimum":"15","lot":"LOT-BK-079","expiry":"2027-09-30","brand":"DOUBLEMINT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10014552-20230927084727.png","attributes":null},{"name":"Bánh mochi vị trà xanh Royal Family hộp 152g","category":"Bánh Kẹo","unit":"Hộp","sku":"10013973HOP","barcode":"4711931012173","cost":"44300","price":"55400","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-080","expiry":"2027-11-30","brand":"ROYAL FAMILY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427526571210013973-hop-snack-tum-ruay-puan-gui-20g-og.jpg","attributes":null},{"name":"Bánh cupcake Solite kem bơ sữa 276g","category":"Bánh Kẹo","unit":"Hộp","sku":"10406906HOP","barcode":"8934680045537","cost":"44500","price":"55600","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-081","expiry":"2027-11-30","brand":"SOLITE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/12/10406906-20231213080802.png","attributes":null},{"name":"Bánh gạo ngọt Orion An vị tự nhiên 14 gói (10.8g/gói)","category":"Bánh Kẹo","unit":"Gói","sku":"10626549G1","barcode":"8936036026177","cost":"17300","price":"21600","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-082","expiry":"2027-11-30","brand":"AN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/img_0957_510c5943-a1f5-4d92-a422-b484a6664cc5-og.png","attributes":null},{"name":"Franzzi Bánh quy vị sô cô la phô mai115g","category":"Bánh Kẹo","unit":"Gói","sku":"10195206G1","barcode":"4897117630192","cost":"31400","price":"39300","tax":"8","opening":"30","minimum":"15","lot":"LOT-BK-083","expiry":"2027-09-30","brand":"NGUYÊN HUY","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/franzzi-banh-quy-vi-so-co-la-pho-mai115g-20230727063937.jpg","attributes":null},{"name":"Bánh Mochi nhân tổng hợp Yuki& Love  450g","category":"Bánh Kẹo","unit":"Hộp","sku":"10014047HOP","barcode":"4712905016104","cost":"121600","price":"152000","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-084","expiry":"2028-01-31","brand":"YUKI&LOVE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/3b48a508bcc8b02a38c15c6e3c9ba484.jpg","attributes":null},{"name":"Kẹo dẻo Starmix Haribo gói 160g","category":"Bánh Kẹo","unit":"Gói","sku":"10014417G1","barcode":"5012035930226","cost":"42000","price":"52500","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-085","expiry":"2028-01-31","brand":"HARIBO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428405933410014417-g1-hat-sen-tuoi-ncs-gui-150g-og.jpg","attributes":null},{"name":"Kẹo gum không đường hương Dâu Bạc Hà Xylitol hộp 58g","category":"Bánh Kẹo","unit":"Hộp","sku":"10014528HOP","barcode":"8934677000457","cost":"24700","price":"30900","tax":"8","opening":"60","minimum":"15","lot":"LOT-BK-086","expiry":"2027-09-30","brand":"XYLITOL","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10014528-min-20230915100942.png","attributes":null},{"name":"Bánh Loacker Socola Quadratini 125g","category":"Bánh Kẹo","unit":"Gói","sku":"10013438G1","barcode":"8000380005963","cost":"58000","price":"72500","tax":"8","opening":"60","minimum":"15","lot":"LOT-BK-087","expiry":"2028-01-31","brand":"LOACKER","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/loacker-banh-socola-quadratini-125g-20230727064656.jpg","attributes":null},{"name":"Bánh snack khoai tây miếng vị mực cay Lay's Stax lon 100g","category":"Bánh Kẹo","unit":"Lon","sku":"10016331LON","barcode":"8850718808410","cost":"23100","price":"28900","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-088","expiry":"2028-04-30","brand":"LAY'S","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-snack-khoai-tay-mieng-vi-muc-cay-lay-s-stax-lon-100g.jpg","attributes":null},{"name":"Snack que nhân sữa Akiko gói 160g","category":"Bánh Kẹo","unit":"Gói","sku":"10014111G1","barcode":"28934803027406","cost":"17000","price":"21200","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-089","expiry":"2028-04-30","brand":"AKIKO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10014111-min-20230915100827.png","attributes":null},{"name":"Bánh que Toppo nhân kem dâu 40g","category":"Bánh Kẹo","unit":"Hộp","sku":"10194740HOP","barcode":"8852008511239","cost":"14900","price":"18600","tax":"8","opening":"60","minimum":"15","lot":"LOT-BK-090","expiry":"2027-09-30","brand":"TOPPO","image":"","attributes":null},{"name":"Bánh snack Swing vị gà Teriyali Osaka Orion gói 90g","category":"Bánh Kẹo","unit":"Gói","sku":"10303866G1","barcode":"8936036024722","cost":"14600","price":"18200","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-091","expiry":"2027-09-30","brand":"SWING","image":"https://s3-hcmc02.higiocloud.vn/images/2022/108g-t32-_327efb84-c73d-4940-891f-b947336c68d7-og.jpg","attributes":null},{"name":"Bánh gạo nướng Orion An vị tảo biển gói 111.3g","category":"Bánh Kẹo","unit":"Gói","sku":"10626550G1","barcode":"8936036026191","cost":"16700","price":"20900","tax":"8","opening":"60","minimum":"15","lot":"LOT-BK-092","expiry":"2028-01-31","brand":"AN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10626550-20230825091413.png","attributes":null},{"name":"Sô cô la KitKat Chunky gói 38g","category":"Bánh Kẹo","unit":"Cái","sku":"10013845CAI","barcode":"66633405","cost":"20000","price":"25000","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-093","expiry":"2028-01-31","brand":"KITKAT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/15027570016286-og.jpg","attributes":null},{"name":"Kẹo dẻo Lot 100 hương xoài 150g","category":"Bánh Kẹo","unit":"Gói","sku":"10014641G1","barcode":"9556296301488","cost":"37600","price":"47000","tax":"8","opening":"30","minimum":"15","lot":"LOT-BK-094","expiry":"2027-09-30","brand":"LOT 100","image":"https://s3-hcmc02.higiocloud.vn/images/2022/keo-deo-lot-100-huong-xoai-150g.jpeg","attributes":null},{"name":"Trái cây sấy Vinamit gói 250g","category":"Bánh Kẹo","unit":"Gói","sku":"10015654G1","barcode":"8934743022963","cost":"60200","price":"75200","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-095","expiry":"2027-09-30","brand":"VINAMIT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427264595910015654-g1-gao-huyet-rong-phyc-tho-vinaseed-hop-1kg-og.jpg","attributes":null},{"name":"Kẹo dẻo Boom vị đào gói 91g","category":"Bánh Kẹo","unit":"Gói","sku":"10195932G1","barcode":"8936036028003","cost":"11900","price":"14900","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-096","expiry":"2028-01-31","brand":"BOOM","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10195932-20230926035912.png","attributes":null},{"name":"Bánh Socola Pie Cadbury Oreo hộp 180g","category":"Bánh Kẹo","unit":"Hộp","sku":"10194651HOP","barcode":"8934680045971","cost":"29000","price":"36200","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-097","expiry":"2027-09-30","brand":"OREO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/12/10194651-20231213075002.png","attributes":null},{"name":"Bánh Mochi đậu đỏ Royal Family 120g","category":"Bánh Kẹo","unit":"Gói","sku":"10013863G1","barcode":"4711931007322","cost":"46100","price":"57600","tax":"8","opening":"40","minimum":"15","lot":"LOT-BK-098","expiry":"2028-04-30","brand":"ROYAL FAMILY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-mochi-dau-do-royal-family-120g.jpg","attributes":null},{"name":"Kẹo Hương Dâu Kem 119/115.5g","category":"Bánh Kẹo","unit":"Gói","sku":"10014735G1","barcode":"8935001703129","cost":"13400","price":"16700","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-099","expiry":"2028-04-30","brand":"ALPENLIEBE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9647437611038-og.jpg","attributes":null},{"name":"Kẹo socola nhân đậu phộng M&M's gói 100g","category":"Bánh Kẹo","unit":"Gói","sku":"10014578G1","barcode":"9300682001311","cost":"50400","price":"63000","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-100","expiry":"2027-11-30","brand":"M&M","image":"","attributes":null},{"name":"Kẹo trái cây Starmix gói 80g","category":"Bánh Kẹo","unit":"Gói","sku":"10014898G1","barcode":"5012035901738","cost":"22800","price":"28500","tax":"8","opening":"75","minimum":"15","lot":"LOT-BK-101","expiry":"2028-04-30","brand":"HARIBO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428405499810014898-g1-sua-duong-the-duong-trang-hazeline-matcha-luu-do-140ml-og.jpg","attributes":null},{"name":"Macca Minh Việt 300g","category":"Bánh Kẹo","unit":"Gói","sku":"10325199G1","barcode":"8936057790620","cost":"100000","price":"125000","tax":"8","opening":"90","minimum":"15","lot":"LOT-BK-102","expiry":"2028-04-30","brand":"MINH VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10325199-min-20230915101334.png","attributes":null},{"name":"Bánh xốp phô mai Cal Cheese Mayora hộp 20 x 8.5g","category":"Bánh Kẹo","unit":"Hộp","sku":"10060926HOP","barcode":"8996001350577","cost":"20200","price":"25300","tax":"8","opening":"30","minimum":"15","lot":"LOT-BK-103","expiry":"2028-04-30","brand":"CAL CHEESE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/cal-cheese-banh-xop-8_51d9457a-0416-4adc-8fde-ee4b4edad0f2-og.5 x18g(t10)","attributes":null},{"name":"Snack  Doritos vị Taco gói 65g","category":"Bánh Kẹo","unit":"Gói","sku":"10604925G1","barcode":"4710543618018","cost":"20600","price":"25800","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-104","expiry":"2028-04-30","brand":"DORITOS","image":"https://s3-hcmc02.higiocloud.vn/images/2022/doritos-snack-taco-65g_9f7e1ca1-bf0f-4363-b46d-603856d64ecc-og.jpg","attributes":null},{"name":"Bánh quy Marine Boy vị tôm nướng môi đỏ Orion hộp 32g","category":"Bánh Kẹo","unit":"Hộp","sku":"10013462HOP","barcode":"8936036021165","cost":"11300","price":"14100","tax":"8","opening":"50","minimum":"15","lot":"LOT-BK-105","expiry":"2028-01-31","brand":"MARINE BOY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mb4_mockup_tom_sacko-removebg-preview_b2abc834-8c76-4a74-8aa8-98eef4dc9179-og.png","attributes":null},{"name":"Miến lẩu Thái Vifon gói 60g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10141826G1","barcode":"8935311111744","cost":"9000","price":"11300","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-106","expiry":"2027-06-30","brand":"VIFON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mien-lau-thai-vifon-goi-60g_b0352f6a-f0dc-48a7-a9f3-2f3a01ce5efe-og.jpg","attributes":null},{"name":"Thùng 24 ly mì Hảo Hảo vị tôm chua cay Acecook  67g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10086322T","barcode":"2050000301544","cost":"186600","price":"233300","tax":"8","opening":"60","minimum":"30","lot":"LOT-MI-107","expiry":"2027-10-31","brand":"HẢO HẢO","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10086322-1--20241119120523.jpg","attributes":null},{"name":"Mì gói khô gà cay Carbonara Samyang 130g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10621936G1","barcode":"8801073113893","cost":"33600","price":"42000","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-108","expiry":"2027-12-31","brand":"SAMYANG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427521465910621936-g1-mo-sutah-bu-cay-samyang-gui-120g-og.jpg","attributes":null},{"name":"Bún bò Huế Vifon Hoàng Gia gói 120g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10141344G1","barcode":"8934561272465","cost":"21800","price":"27300","tax":"8","opening":"80","minimum":"30","lot":"LOT-MI-109","expiry":"2027-12-31","brand":"VIFON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/bun-bo-hue-vifon-hoang-gia-goi-120g_3671eff9-51d4-4f0e-b736-02696815fc73-og.jpg","attributes":null},{"name":"Bánh tráng Safoco Việt Nam gói 200g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007844G1","barcode":"8934678040018","cost":"12600","price":"15700","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-110","expiry":"2027-06-30","brand":"SAFOCO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/safoco-banh-trang-viet-nam-goi-200g-20230727064522.jpg","attributes":null},{"name":"Phở Bò Chin su  Story có thịt tô 131g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Tô","sku":"10142196ZT1","barcode":"8936136167053","cost":"27000","price":"33700","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-111","expiry":"2027-06-30","brand":"CHIN-SU","image":"https://s3-hcmc02.higiocloud.vn/images/2024/10/frame-2-2--20241026061033.jpg","attributes":null},{"name":"Phở bò ăn liền Đệ Nhất Vina Acecook gói 65g/68g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007938G1","barcode":"8934563215132","cost":"6900","price":"8600","tax":"8","opening":"80","minimum":"30","lot":"LOT-MI-112","expiry":"2027-10-31","brand":"ĐỆ NHẤT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/68g_54fdd533-c200-4dd5-a93f-0216f0572544-og.jpg","attributes":null},{"name":"Mì Udon Sưki Sưki Teriyaki 82g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10140870G1","barcode":"8934563147167","cost":"7900","price":"9900","tax":"8","opening":"80","minimum":"30","lot":"LOT-MI-113","expiry":"2027-06-30","brand":"UDON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mi-udon-suki-suki-teriyaki-82g_30de52ff-c75d-4822-9840-bda0057d201d-og.jpg","attributes":null},{"name":"Tokpokki Hàn Quốc vị phô mai gói 140g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10141088G1","barcode":"8935304200660","cost":"20800","price":"26000","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-114","expiry":"2027-06-30","brand":"","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10141088-20230906071548.jpeg","attributes":null},{"name":"Cháo bổ dưỡng gà ác nhân sâm SG Food gói 240g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10600868G1","barcode":"8936013234205","cost":"26600","price":"33200","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-115","expiry":"2027-12-31","brand":"SG FOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2022/chao-bo-duong-ga-ac-nhan-sam-sg-food-goi-240g.jpg","attributes":null},{"name":"Mì Ý Angel Hair Barilla hộp 500g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007756G1","barcode":"8076800195019","cost":"66400","price":"83000","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-116","expiry":"2027-06-30","brand":"BARILLA","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mi-soi-barilla-capellini-hop-500g.jpg","attributes":null},{"name":"Mì ly Mini Doraemon vị Hải Sản Chua Ngọt 53g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Ly","sku":"10180810LY","barcode":"8934563680114","cost":"9200","price":"11500","tax":"8","opening":"60","minimum":"30","lot":"LOT-MI-117","expiry":"2027-10-31","brand":"ACECOOK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mi-ly-mini-doraemon-vi-hai-san-chua-ngot-53g-20221014061904-og.jpg","attributes":null},{"name":"Mì ăn liền khoai tây sườn ngủ quả Omachi thùng 30 gói x 80g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10007925T","barcode":"18936136164653","cost":"218400","price":"273000","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-118","expiry":"2027-12-31","brand":"OMACHI","image":"https://s3-hcmc02.higiocloud.vn/images/2024/12/hopomc_hoixuan_30_su-o-çn_optimized-20241231073547.png","attributes":null},{"name":"Mì chũ Thiên Nhiên Xanh gói 1kg","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10306455G1","barcode":"8936113720035","cost":"63400","price":"79300","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-119","expiry":"2027-12-31","brand":"THIÊN NHIÊN XANH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/10218969694238-og.jpg","attributes":null},{"name":"Miến Phú Hương Yến tiệc Vina Acecook gói 210g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007945G1","barcode":"8934563321406","cost":"31800","price":"39700","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-120","expiry":"2027-08-31","brand":"PHÚ HƯƠNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mien-phu-huong-yen-tiec-vina-acecook-goi-210g_ce6a5539-0bef-4acc-9dce-f9ab37d7c2bd-og.jpg","attributes":null},{"name":"MEIZAN Mì Chay Cao Cấp Meizan 250g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10622826G1","barcode":"8938509627188","cost":"16500","price":"20600","tax":"8","opening":"80","minimum":"30","lot":"LOT-MI-121","expiry":"2027-08-31","brand":"MEIZAN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/05/mi-chay-cao-cap-meizan-250g-20230531024010.png","attributes":null},{"name":"Mì ăn liền Koreno vị kim chi Paldo gói 100g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007821G1","barcode":"8936028640053","cost":"9800","price":"12200","tax":"8","opening":"80","minimum":"30","lot":"LOT-MI-122","expiry":"2027-12-31","brand":"KORENO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mi-vi-kim-chi-koreno-paldo-t24-goix100g_71f0ea04-73a9-42e7-b7b5-81c78597050d-og.jpg","attributes":null},{"name":"Mì chay rau nấm Vifon gói 65g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10008254G1","barcode":"8934561252030","cost":"3600","price":"4500","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-123","expiry":"2027-12-31","brand":"VIFON","image":"","attributes":null},{"name":"Bánh gạo Topokki cay ngọt Young Poong hộp 140g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10056346G1","barcode":"8809054400888","cost":"38800","price":"48500","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-124","expiry":"2027-06-30","brand":"YOUNG POONG","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/c3e124fc4fbdd65c4cb47c75a7444cd0-20230727070734.jpg","attributes":null},{"name":"Phở thịt gà Vifon bát 120g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007963G1","barcode":"8934561010081","cost":"23500","price":"29400","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-125","expiry":"2027-08-31","brand":"VIFON","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10007963-20230912044544.jpeg","attributes":null},{"name":"Tokpokki MiWon Hàn Quốc vị phô mai gói 140g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10181049G1","barcode":"8935304200165","cost":"28800","price":"36000","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-126","expiry":"2027-08-31","brand":"","image":"https://s3-hcmc02.higiocloud.vn/images/2023/06/tokpokki-han-quoc-ofood-140g-vi-pho-mai-20230628103257.jpg","attributes":null},{"name":"Thùng 40 gói mì xào khô vị cay nồng Goreng Pedas indomie 79g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10008343T","barcode":"2050000666902","cost":"187200","price":"234000","tax":"8","opening":"80","minimum":"30","lot":"LOT-MI-127","expiry":"2027-06-30","brand":"INDOMIE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428347664210008343-t-bung-tay-trang-ipek-cotton-pads-120-mieng-og.jpg","attributes":null},{"name":"Thùng 30 gói mì hương vị thịt bằm Đệ Nhất gói 83g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10007891T","barcode":"8934563305246","cost":"205300","price":"256600","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-128","expiry":"2027-12-31","brand":"ĐỆ NHẤT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428616348110007891-t-thung-24-ly-mo-handy-hao-hao-tum-chua-cay--67g-og.jpg","attributes":null},{"name":"Mì Kokomi Đại Tôm Chua Cay 65g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Hộp","sku":"10602825HOP","barcode":"8936017369019","cost":"6100","price":"7600","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-129","expiry":"2027-08-31","brand":"KOKOMI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/10/mockup_kkm-65g-cup_1_new-20231024064248.png","attributes":null},{"name":"Tokpokki Hàn Quốc  vị chua ngọt hộp 105g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Hộp","sku":"10141091HOP","barcode":"8935304200585","cost":"20800","price":"26000","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-130","expiry":"2027-12-31","brand":"","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10141091-20230831064215.jpg","attributes":null},{"name":"Mì vị bò cay Paldo gói 1kg","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007837G1","barcode":"8936028640350","cost":"60000","price":"75000","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-131","expiry":"2027-08-31","brand":"JUMBO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427573340910007837-g1-mo-an-lien-koreno-jumbo-vi-kim-chi-paldo-tyi-1kg-og.jpg","attributes":null},{"name":"Miến Phú Hương Hương vị Gà  gói 53g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10141178G1","barcode":"8934563358112","cost":"9500","price":"11900","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-132","expiry":"2027-10-31","brand":"PHÚ HƯƠNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mien-phu-huong-huong-vi-ga-goi-53g_933c885c-25ef-47f6-b757-15007ea116ce-og.png","attributes":null},{"name":"Mì chũ Thiên Nhiên Xanh gói 500g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10306454G1","barcode":"8936113720042","cost":"32200","price":"40200","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-133","expiry":"2027-10-31","brand":"THIÊN NHIÊN XANH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/mi-chu-thien-nhien-xanh-goi-500g_63c2766c-1e66-4b51-a73e-7f7989a0ec13-og.jpg","attributes":null},{"name":"Thùng 30 gói mì ăn liền khoai tây Cung Đình Micoem vị gà hầm 79g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10007768T","barcode":"18936010680385","cost":"195200","price":"244000","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-134","expiry":"2027-12-31","brand":"CUNG ĐÌNH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428198362610007768-t-thung-30-gui-mo-an-lien-khoai-toy-cung-donh-micoem-vi-lau-tum-chua-cay--80g-og.jpg","attributes":null},{"name":"Mì bò hầm Ottogi Lốc 8 gói x 120g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Lốc, Lô, Lố","sku":"10622859LOC","barcode":"8936049051463","cost":"80200","price":"100200","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-135","expiry":"2027-08-31","brand":"OTOKI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10622859-20230814104150.png","attributes":null},{"name":"Thùng 24 gói mì ăn liền Siukay cay 7 cấp độ vị bò Acecook 127g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10600866T","barcode":"8934563322830","cost":"258800","price":"323500","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-136","expiry":"2027-08-31","brand":"ACECOOK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428618604810600866-t-pho-gui-de-nhat-pho-huong-vi-pho-nghou-acecook-gui-64g-og.jpg","attributes":null},{"name":"Thùng 18 hộp mì Omachi sườn hầm ngũ quả 92/95g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Thùng","sku":"10638471T","barcode":"18936136160952","cost":"195600","price":"244500","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-137","expiry":"2027-08-31","brand":"OMACHI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427594666410638471-t-thung-12-tu-mo-omachi-tum-chua-cay-5-sao-90g-og.jpg","attributes":null},{"name":"Bánh tráng siêu mỏng Tinh Nguyên 180g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10281007G1","barcode":"8936076454077","cost":"16100","price":"20100","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-138","expiry":"2027-08-31","brand":"TINH NGUYÊN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-trang-sieu-mong-tinh-nguyen-180g-20221007081001-og.jpg","attributes":null},{"name":"Mì ăn liền Koreno Jumbo vị kim chi Paldo túi 1kg","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007824G1","barcode":"8936028640367","cost":"60000","price":"75000","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-139","expiry":"2027-10-31","brand":"JUMBO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427573252610007824-g1-my-ly-anlien-koreno-vi-kim-chi-65g-og.jpg","attributes":null},{"name":"Miến dong Bắc Kạn Thiên Nhiên Xanh 500g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10618196G1","barcode":"8936113720332","cost":"67500","price":"84400","tax":"8","opening":"100","minimum":"30","lot":"LOT-MI-140","expiry":"2027-10-31","brand":"THIÊN NHIÊN XANH","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10618196-min-20230915101722.png","attributes":null},{"name":"Mỳ ly khô gà cay Samyang vị phô mai 70g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Ly","sku":"10180829LY","barcode":"8801073211254","cost":"31800","price":"39800","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-141","expiry":"2027-10-31","brand":"SAMYANG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/my-ly-kho-ga-cay-samyang-vi-pho-mai-70g.jpg","attributes":null},{"name":"Mì tương đen Bắc Kinh Ottogi gói 83g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10615397G1","barcode":"8936049051395","cost":"7600","price":"9500","tax":"8","opening":"50","minimum":"30","lot":"LOT-MI-142","expiry":"2027-10-31","brand":"OTOKI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427579828910615397-g1-mo-ottogi-yeul-tu-giay-cay-105g-og.jpg","attributes":null},{"name":"Mì Koreno vị tôm gói 1kg","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10007825G1","barcode":"8936028640374","cost":"65200","price":"81500","tax":"8","opening":"150","minimum":"30","lot":"LOT-MI-143","expiry":"2027-10-31","brand":"JUMBO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10007825-20230825084450.png","attributes":null},{"name":"Cháo gà Vifon gói 50g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10141805G1","barcode":"8935311110945","cost":"3200","price":"4000","tax":"8","opening":"120","minimum":"30","lot":"LOT-MI-144","expiry":"2027-12-31","brand":"VIFON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/a.png","attributes":null},{"name":"Hoàng Gia Miến Cua Vifon gói 105g","category":"Mì - Thực Phẩm Ăn Liền","unit":"Gói","sku":"10141807G1","barcode":"8935311111515","cost":"17000","price":"21300","tax":"8","opening":"60","minimum":"30","lot":"LOT-MI-145","expiry":"2027-12-31","brand":"VIFON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/hoang-gia-mien-cua-vifon-goi-105g_36cd27b2-38b3-4bce-a6ff-85cf968e6c34-og.jpg","attributes":null},{"name":"Lốc 4 chai bia Blanc 330ml","category":"Đồ uống có cồn","unit":"Gói 4","sku":"10195653G4","barcode":"8934692090082","cost":"71200","price":"89000","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-146","expiry":"2028-03-31","brand":"BLANC","image":"https://s3-hcmc02.higiocloud.vn/images/2022/369714_a8d7db40-523e-4d27-9979-973cf6dabbc4-og.jpg","attributes":null},{"name":"Bia Budweiser Budvar thùng 24 lon x 500ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10011936T","barcode":"8594403704921","cost":"1264000","price":"1580000","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-147","expiry":"2027-12-31","brand":"BUDWEISER BUDVAR","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428537117510011936-t-byn-tuoi-soi-nho-ba-khonh-gui-500g-og.jpg","attributes":null},{"name":"Thùng 24 lon Nước táo lên men Strongbow Apple Ciders Dark Fruit 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10604941T","barcode":"8934822174514","cost":"360000","price":"450000","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-148","expiry":"2028-03-31","brand":"STRONGBOW","image":"https://s3-hcmc02.higiocloud.vn/images/2026/09/strongbow-dark-t24-20260918093205.jpg","attributes":null},{"name":"Lốc 6 lon bia Sapporo 100 330ml","category":"Đồ uống có cồn","unit":"Gói 6","sku":"10196046G6","barcode":"8936061260508","cost":"104800","price":"131000","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-149","expiry":"2027-12-31","brand":"SAPPORO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/dkjgu11tgpv7oahdwkq6cto1y5jbzvfaa6lsuqkj.png","attributes":null},{"name":"Bia Huda Carlsberg thùng 24 lon x 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10011944T","barcode":"8934692070176","cost":"230400","price":"288000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-150","expiry":"2027-10-31","brand":"HUDA","image":"https://s3-hcmc02.higiocloud.vn/images/2025/05/43-20250529080913.png","attributes":null},{"name":"Thùng 24 lon bia Tiger Crystal  330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10012008T","barcode":"8936029811063","cost":"328000","price":"410000","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-151","expiry":"2027-10-31","brand":"TIGER","image":"https://s3-hcmc02.higiocloud.vn/images/2026/09/tiger-crystal-t24-20260918034706.jpg","attributes":null},{"name":"Bia Red Ruby lon 330ml","category":"Đồ uống có cồn","unit":"Lon","sku":"10150217LON","barcode":"8938508429127","cost":"10300","price":"12900","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-152","expiry":"2028-03-31","brand":"RED RUBY","image":"https://s3-hcmc02.higiocloud.vn/images/2025/04/10150217-20250425201029.png","attributes":null},{"name":"Bia Tuborg Ice lon 330ml","category":"Đồ uống có cồn","unit":"Lon","sku":"10197242LON","barcode":"8934692040056","cost":"13500","price":"16900","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-153","expiry":"2028-03-31","brand":"TUBORG","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/la2jkeeegsopmuhzovkg-20230727061619.jpg","attributes":null},{"name":"Bia lon Black Đại Việt 330ml","category":"Đồ uống có cồn","unit":"Lon","sku":"10196846LON","barcode":"8936067892420","cost":"23700","price":"29600","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-154","expiry":"2027-12-31","brand":"ĐẠI VIỆT","image":"","attributes":null},{"name":"Bia TRÚC BẠCH lon sleek 330ml","category":"Đồ uống có cồn","unit":"Lon","sku":"10195953LON","barcode":"8936000442064","cost":"16000","price":"20000","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-155","expiry":"2028-03-31","brand":"TRÚC BẠCH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/6b15c8f430495081622804ccef0c062a-20221014022006-og.png","attributes":null},{"name":"Bia Tuborg  lon 330ml","category":"Đồ uống có cồn","unit":"Lon","sku":"10300005LON","barcode":"8934692040018","cost":"13200","price":"16500","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-156","expiry":"2028-03-31","brand":"TUBORG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/17370598637598-og.jpg","attributes":null},{"name":"Thùng 24 lon bia hơi Hà Nội 500ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10195074T","barcode":"8936000443917","cost":"328800","price":"411000","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-157","expiry":"2027-10-31","brand":"BIA HÀ NỘI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/image_61ebaf2e8347b_biahn123-og.jpg","attributes":null},{"name":"Khay 24 lon nước táo lên men Strongbow vị Dâu đỏ 320ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10601528T","barcode":"8934822121310","cost":"360000","price":"450000","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-158","expiry":"2027-08-31","brand":"STRONGBOW","image":"https://s3-hcmc02.higiocloud.vn/images/2026/09/strongbow-red-t24-20260918093501.jpg","attributes":null},{"name":"Thùng 12 lon bia Sapporo 500ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10194880T","barcode":"8936061260454","cost":"297600","price":"372000","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-159","expiry":"2027-12-31","brand":"SAPPORO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/8936061260454-sapporo-500ml-thung-20230425083916.png","attributes":null},{"name":"Lốc 4 lon bia Edelweiss 330ml","category":"Đồ uống có cồn","unit":"Gói 4","sku":"10195651G4","barcode":"8934822392116","cost":"69600","price":"87000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-160","expiry":"2027-08-31","brand":"EDELWEISS","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9028800640968_79f455b1-3221-4676-a55f-f4ae3491d4cc-og.jpg","attributes":null},{"name":"Thùng 24 lon bia Heineken Silver 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10620864T","barcode":"8934822201319","cost":"379200","price":"474000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-161","expiry":"2028-03-31","brand":"HEINEKEN","image":"https://s3-hcmc02.higiocloud.vn/images/2026/09/heineken-silver-330ml-t24s-20260918033356.jpg","attributes":null},{"name":"Bia Sapporo Premium lốc 6 lon x 650ml","category":"Đồ uống có cồn","unit":"Gói 6","sku":"10011934G6","barcode":"8936061260140","cost":"364000","price":"455000","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-162","expiry":"2028-03-31","brand":"SAPPORO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/8936061260355-sapporo-650ml-thung-20230425084140.png","attributes":null},{"name":"Thùng 24 lon bia Carlsberg Smooth Draught 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10604143T","barcode":"8934692020072","cost":"340800","price":"426000","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-163","expiry":"2027-10-31","brand":"CARLSBERG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/bia-carlsberg-thung-24-lon-x-330ml-20221017064744-og.jpg","attributes":null},{"name":"Bia Sapporo Premium thùng 24 lon x 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10012014T","barcode":"8936061260249","cost":"387200","price":"484000","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-164","expiry":"2027-10-31","brand":"SAPPORO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/05/bia-sapporo-premium-lon-330ml-20230526095011.png","attributes":null},{"name":"Khay 24 lon nước táo lên men Strongbowvị Táo nguyên bản 320ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10601525T","barcode":"8934822114510","cost":"360000","price":"450000","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-165","expiry":"2028-03-31","brand":"STRONGBOW","image":"https://s3-hcmc02.higiocloud.vn/images/2026/09/strong-gold-t24-20260918094240.jpg","attributes":null},{"name":"Thùng 24 lon bia Hà Nội  Premium lon Sleek 300ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10195954T","barcode":"8936000441005","cost":"264800","price":"331000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-166","expiry":"2027-12-31","brand":"BIA HÀ NỘI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/thung-24-lon-bia-ha-noi-premium-lon-sleek-300ml-20221014061836-og.jpg","attributes":null},{"name":"Thùng 24 lon Budweiser lon Sleek 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10195647T","barcode":"8936094291012","cost":"345600","price":"432000","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-167","expiry":"2028-03-31","brand":"BUDWEISER","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10195647-3--20241108070719.jpg","attributes":null},{"name":"Thùng 24 lon bia Budweiser Budvar 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10011980T","barcode":"8594403313024","cost":"932000","price":"1165000","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-168","expiry":"2027-08-31","brand":"BUDWEISER BUDVAR","image":"https://s3-hcmc02.higiocloud.vn/images/2022/budweiser-budvar-bia-lon-330ml-t24-20221017061349-og.jpg","attributes":null},{"name":"Thùng 24 lon Bia Saigon lager 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10301075T","barcode":"18935012413328","cost":"228000","price":"285000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-169","expiry":"2027-12-31","brand":"BIA SÀI GÒN","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10301075-2--20241117101430.jpg","attributes":null},{"name":"Thùng 12 lon  Bia  Budweiser 500ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10237363T","barcode":"8936094291326","cost":"295200","price":"369000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-170","expiry":"2028-03-31","brand":"BUDWEISER","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428537250410237363-t-bia-budweiser-budvar-thung-24-chai-x-330ml-og.jpg","attributes":null},{"name":"Bia Budweiser Budvar chai 330ml","category":"Đồ uống có cồn","unit":"Chai","sku":"10061086CHA","barcode":"8594403703382","cost":"44400","price":"55500","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-171","expiry":"2028-03-31","brand":"BUDWEISER BUDVAR","image":"https://s3-hcmc02.higiocloud.vn/images/2022/bia-budweiser-budvar-chai-330ml.jpg","attributes":null},{"name":"Lốc 6 lon bia Blanc 330ml","category":"Đồ uống có cồn","unit":"Gói 6","sku":"10195652G6","barcode":"8934692090099","cost":"92800","price":"116000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-172","expiry":"2027-08-31","brand":"BLANC","image":"https://s3-hcmc02.higiocloud.vn/images/2022/e28bddf773ce9ecbeb2b30c858cd256e.jpg_684x684q90_7d5a771a-0043-4d13-a2cb-f0e5d251668c-og.jpg","attributes":null},{"name":"Thùng 24 chai bia Budweiser Budvar 330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10011935T","barcode":"8594403430127","cost":"947200","price":"1184000","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-173","expiry":"2027-08-31","brand":"BUDWEISER BUDVAR","image":"","attributes":null},{"name":"Bia đào  Hoegaarden lon sleek 500ml","category":"Đồ uống có cồn","unit":"Lon","sku":"10197245LON","barcode":"8936036201642","cost":"31500","price":"39400","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-174","expiry":"2027-12-31","brand":"HOEGAARDEN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/11/10197245-20231124065535.jpg","attributes":null},{"name":"Thùng 24 chai bia Corona Extra 355ml/330ml","category":"Đồ uống có cồn","unit":"Thùng","sku":"10011975T","barcode":"7501064191459","cost":"548000","price":"685000","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-175","expiry":"2027-08-31","brand":"CORONA EXTRA","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10011975-20230808040737.png","attributes":null},{"name":"Thùng 24 lon nước ngọt Mirinda  sleek 330ml","category":"Đồ Uống - Giải Khát","unit":"Thùng","sku":"10071579T","barcode":"58934588882222","cost":"177000","price":"221200","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-176","expiry":"2027-08-31","brand":"MIRINDA","image":"https://s3-hcmc02.higiocloud.vn/images/2025/12/slide17-20251228215327.png","attributes":null},{"name":"Nước hương dừa thạch dừa Mogu chai 320ml","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10150488CHA","barcode":"8850389106273","cost":"16600","price":"20700","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-177","expiry":"2027-08-31","brand":"MOGU","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428178196710150488-cha-khan-tam-mollis-bmt4-60x120-cm-og.jpg","attributes":null},{"name":"Tổ yến nguyên chất chưng sẵn vị hạt sen Yến Việt hộp  65ml","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10011433HOP","barcode":"8938503416115","cost":"235200","price":"294000","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-178","expiry":"2027-10-31","brand":"YẾN VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2025/12/hqt-sen-10011433-20251208042415.png","attributes":null},{"name":"Thực phẩm bổ sung nước chanh C-Vitt Vitamin C 140ml","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10197234CHA","barcode":"8851123237000","cost":"12400","price":"15500","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-179","expiry":"2027-12-31","brand":"C-VITT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/chanh-20230822032132.png","attributes":null},{"name":"PEPSI NGK c.gaz v.chanh k.calo chai390ml","category":"Đồ Uống - Giải Khát","unit":"Thùng","sku":"10196623T","barcode":"8934588673320","cost":"140600","price":"175800","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-180","expiry":"2027-08-31","brand":"PEPSI","image":"","attributes":null},{"name":"Thùng 24 lon nước tăng lực STING hương dâu 330ml/320ml","category":"Đồ Uống - Giải Khát","unit":"Thùng","sku":"10056551T","barcode":"58934588232225","cost":"211600","price":"264500","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-181","expiry":"2027-08-31","brand":"STING","image":"https://s3-hcmc02.higiocloud.vn/images/2025/12/slide45-20251228220808.png","attributes":null},{"name":"Trà Đại Gia bắc thái gói 500g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10012836G1","barcode":"8935137601122","cost":"144600","price":"180800","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-182","expiry":"2027-12-31","brand":"ĐẠI GIA","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9519075131422-og.jpg","attributes":null},{"name":"Nước tăng lực Wake Up 247 330ml","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10625441CHA","barcode":"8934683008867","cost":"9700","price":"12100","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-183","expiry":"2028-03-31","brand":"WAKE-UP","image":"https://s3-hcmc02.higiocloud.vn/images/2025/04/10625441-1--20250425201810.png","attributes":null},{"name":"Thùng 24 lon nước ép cam Twister Tropicana lon 320ml","category":"Đồ Uống - Giải Khát","unit":"Thùng","sku":"10011223T","barcode":"58934588192116","cost":"195600","price":"244500","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-184","expiry":"2027-10-31","brand":"TWISTER","image":"https://s3-hcmc02.higiocloud.vn/images/2025/12/slide42-20251228221913.png","attributes":null},{"name":"Nước giải khát Coca Cola chai 1.5lít","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10011250CHA","barcode":"8935049500421","cost":"12700","price":"15900","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-185","expiry":"2028-03-31","brand":"COCA-COLA","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10011250-20241117102306.jpg","attributes":null},{"name":"Nước Trái Cây Cao Cấp Fruit Love Kiwi Táo - Hộp 1L","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10150722HOP","barcode":"8934673700528","cost":"57400","price":"71800","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-186","expiry":"2027-10-31","brand":"VFRESH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427276332010150722-hop-phu-mai-vinamilk-hụp-120g-(8-mióng)-og.jpg","attributes":null},{"name":"Cà phê đen hòa tan G7 hộp 50 gói x 2g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10639206HOP","barcode":"8935024171370","cost":"104500","price":"130600","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-187","expiry":"2027-10-31","brand":"G7","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ca-phe-den-hoa-tan-g7-hop-50-goi-x-2g_0e5796b3-e7f0-4ecc-8e4b-07276a309f5c-og.jpg","attributes":null},{"name":"Cà phê Khát Vọng Trung Nguyên gói 500g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10013214G1","barcode":"8935024115145","cost":"88900","price":"111100","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-188","expiry":"2028-03-31","brand":"TRUNG NGUYÊN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ca-phe-khat-vong-trung-nguyen-goi-500g_e74179c3-356d-4181-9355-1e0df7c14f28-og.jpg","attributes":null},{"name":"Nước tăng lực Thums Up hương Kiwi chai 330ml","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10197494CHA","barcode":"8935049500230","cost":"7800","price":"9700","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-189","expiry":"2027-10-31","brand":"THUMS UP","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/nuoc-tang-luc-thums-up-charged-kiwi-chai-330ml-202306020856151148-20230707025726.jpg","attributes":null},{"name":"Trà hoa Atiso thượng hạng Vĩnh Tiến túi 200g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10012891G1","barcode":"8935115701141","cost":"102600","price":"128300","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-190","expiry":"2027-10-31","brand":"VĨNH TIẾN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/tra-hoa-atiso-thuong-hang-vinh-tien-tui-200g-20221007081139-og.jpg","attributes":null},{"name":"Cà phê Nâu Trung Nguyên Sức sống gói 500g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10013128G1","barcode":"8935024115206","cost":"112600","price":"140800","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-191","expiry":"2028-03-31","brand":"TRUNG NGUYÊN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9342835228702-og.jpg","attributes":null},{"name":"Cà phê đen hòa tan G7 hộp 30g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10012824HOP","barcode":"66631348","cost":"34000","price":"42500","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-192","expiry":"2027-12-31","brand":"G7","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ca-phe-den-hoa-tan-g7-hop-30g_356def82-47c5-49f0-8d25-ceff8062696f-og.jpg","attributes":null},{"name":"Cà phê Passiona G7 Trung Nguyên hộp 224g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10012826HOP","barcode":"8935024122464","cost":"72600","price":"90800","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-193","expiry":"2027-12-31","brand":"TRUNG NGUYÊN LEGEND","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ca-phe-passiona-g7-trung-nguyen-hop-224g-20221007081023-og.jpg","attributes":null},{"name":"Cà phê Culi Highlands Coffee gói 200g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10012918G1","barcode":"8935037704015","cost":"100600","price":"125800","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-194","expiry":"2027-08-31","brand":"HIGHLANDS COFFEE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428399342110012918-g1-cà-pho-rang-xay-sành-dieu-highlands-coffee-gui-200g-og.jpg","attributes":null},{"name":"Trà hoa Atiso túi lọc Vĩnh Tiến gói 400g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10012893G1","barcode":"8935115701387","cost":"146300","price":"182900","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-195","expiry":"2028-03-31","brand":"VĨNH TIẾN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/tra-hoa-atiso-tui-loc-vinh-tien-goi-400g-20221007081009-og.jpg","attributes":null},{"name":"Trà sữa trân châu Hoàng Gia Hillway  260g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10197440HOP","barcode":"8936024247089","cost":"33100","price":"41400","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-196","expiry":"2027-10-31","brand":"HILLWAY","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/mecrfle9kzmx9-20230727070812.jpg","attributes":null},{"name":"Nước giải khát có gas 7 Up chai 1.5L","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10011242CHA","barcode":"8934588023064","cost":"17000","price":"21200","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-197","expiry":"2028-03-31","brand":"7UP","image":"https://s3-hcmc02.higiocloud.vn/images/2025/12/slide33-20251228214020.png","attributes":null},{"name":"Lốc 6 lon nước giải khát Coca Cola  320ml","category":"Đồ Uống - Giải Khát","unit":"Gói 6","sku":"10011650G6","barcode":"8935049590019","cost":"38300","price":"47900","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-198","expiry":"2027-12-31","brand":"COCA-COLA","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10011650-3--20241119120812.jpg","attributes":null},{"name":"Nước đào Vfresh Vinamilkhộp 1 lít","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10011177HOP","barcode":"8934673701402","cost":"40100","price":"50100","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-199","expiry":"2028-03-31","brand":"VINAMILK","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10011177-20230927041647.png","attributes":null},{"name":"Trà việt quất TVT chai 470ml","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10197076CHA","barcode":"8936067892789","cost":"10400","price":"13000","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-200","expiry":"2027-12-31","brand":"TVT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/vietquat-2--20230418043737.png","attributes":null},{"name":"Nước uống đóng chai Aquafina 1.5 lít","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10011217CHA","barcode":"8934588063060","cost":"8700","price":"10900","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-201","expiry":"2027-12-31","brand":"AQUAFINA","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10011217-1--20230914022420.png","attributes":null},{"name":"Trà Ô long Tea+ Plus Pepsico thùng 24 chai x 350ml","category":"Đồ Uống - Giải Khát","unit":"Thùng","sku":"10013198T","barcode":"8934588873423","cost":"150200","price":"187800","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-202","expiry":"2028-03-31","brand":"TEA+","image":"https://s3-hcmc02.higiocloud.vn/images/2024/05/1-tea-320-t24-20240528031842.jpg","attributes":null},{"name":"Café Trung Nguyên Legend Classic 357g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10165681HOP","barcode":"8935024170519","cost":"80000","price":"100000","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-203","expiry":"2028-03-31","brand":"TRUNG NGUYÊN LEGEND","image":"https://s3-hcmc02.higiocloud.vn/images/2022/trung-nguyen-cafe-legend-classic-357gt12_b6c6ee11-16cc-4838-bb0b-0ad8e5fc62b3-og.jpg","attributes":null},{"name":"Cà phê Cappuccino Trung Nguyên dừa hộp 216g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10150032HOP","barcode":"8935024170403","cost":"72200","price":"90300","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-204","expiry":"2027-10-31","brand":"TRUNG NGUYÊN LEGEND","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10150032-20230825104029.jpg","attributes":null},{"name":"Nước giải khát Coca-Cola Zero chai nhựa 1,5lít","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10307381CHA","barcode":"8935049510147","cost":"12700","price":"15900","tax":"8","opening":"120","minimum":"24","lot":"LOT-DU-205","expiry":"2027-12-31","brand":"COCA-COLA","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10307381-20241117102456.jpg","attributes":null},{"name":"Nước tăng lực Monster Energy Ultra Paradise 355ml","category":"Đồ Uống - Giải Khát","unit":"Lon","sku":"10197238LON","barcode":"4897036693636","cost":"21400","price":"26800","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-206","expiry":"2027-12-31","brand":"MONSTER","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/79247489bbcc402abaf15619064310a1-20230707022847.jpeg","attributes":null},{"name":"Cà phê Sáng Tạo số 5 gói 340g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10013015G1","barcode":"8935024163542","cost":"150200","price":"187800","tax":"8","opening":"180","minimum":"24","lot":"LOT-DU-207","expiry":"2027-12-31","brand":"TRUNG NGUYÊN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10013015-20230830034309.jpeg","attributes":null},{"name":"Lốc 6 chai nước giải khát không gas Good Mood vị sữa chua 455ml","category":"Đồ Uống - Giải Khát","unit":"Gói 6","sku":"10620855G6","barcode":"2050000738234","cost":"42900","price":"53600","tax":"8","opening":"60","minimum":"24","lot":"LOT-DU-208","expiry":"2028-03-31","brand":"GOOD MOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/sua-chua-loc-20230914042401.png","attributes":null},{"name":"Cà phê phố sữa đá MacCoffee (24gx10) 240g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10012928HOP","barcode":"8936024241667","cost":"55000","price":"68700","tax":"8","opening":"96","minimum":"24","lot":"LOT-DU-209","expiry":"2027-08-31","brand":"MACCOFFEE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/maccoffee-cà-phe-phó-sũa-dá-24gx10--20230707030351.png","attributes":null},{"name":"Cà phê Sữa Highland lon 185ml","category":"Đồ Uống - Giải Khát","unit":"Lon","sku":"10197241LON","barcode":"8936079140021","cost":"10800","price":"13500","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-210","expiry":"2027-08-31","brand":"HIGHLANDS COFFEE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/highland-ca-phe-sua-lon-185ml-20230727063159.jpg","attributes":null},{"name":"Trà sữa Kirin 1.5L","category":"Đồ Uống - Giải Khát","unit":"Chai","sku":"10226650CHA","barcode":"4909411031923","cost":"84100","price":"105100","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-211","expiry":"2028-03-31","brand":"KIRIN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9520445849630-og.jpg","attributes":null},{"name":"Nước Kombucha cam đào 250ml","category":"Đồ Uống - Giải Khát","unit":"Lon","sku":"10197235LON","barcode":"8936185350130","cost":"24200","price":"30200","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-212","expiry":"2027-12-31","brand":"KOMBUCHA","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/tpbs-star-kombucha-cam-dao-20230707023108.png","attributes":null},{"name":"Lốc 6 chai nước ngọt coca 600ml","category":"Đồ Uống - Giải Khát","unit":"Gói 6","sku":"10314408G6","barcode":"2050000780158","cost":"47900","price":"59900","tax":"8","opening":"240","minimum":"24","lot":"LOT-DU-213","expiry":"2027-10-31","brand":"COCA-COLA","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10314408-6-20230927045647.png","attributes":null},{"name":"Cà phê hòa tan 3in1 G7 hộp 288g","category":"Đồ Uống - Giải Khát","unit":"Hộp","sku":"10012821HOP","barcode":"66631345","cost":"59500","price":"74400","tax":"8","opening":"144","minimum":"24","lot":"LOT-DU-214","expiry":"2027-12-31","brand":"G7","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428423469710012821-hop-gà-ta-huynh-de-benh-minh-og.jpg","attributes":null},{"name":"Ngũ cốc dinh dưỡng Nesvita nguyên cám gói 400g","category":"Đồ Uống - Giải Khát","unit":"Gói","sku":"10321165G1","barcode":"8934804030357","cost":"54200","price":"67700","tax":"8","opening":"72","minimum":"24","lot":"LOT-DU-215","expiry":"2027-10-31","brand":"NESVITA","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ngu-coc-dinh-duong-nesvita-nguyen-cam-goi-400g.jpg","attributes":null},{"name":"Gạo ST25 Giống Cây Trồng TW túi 3kg","category":"Thực Phẩm Khô","unit":"Gói","sku":"10141040G1","barcode":"8936089504912","cost":"71900","price":"89900","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-216","expiry":"2028-06-30","brand":"VINASEED","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427264225210141040-g1-gao-tron-chou-huong-vinaseed-tyi-5kg-og.jpg","attributes":null},{"name":"Cá ngừ đại dương ngâm dầu Seaspimex hộp 185g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10007368HOP","barcode":"8935025531029","cost":"36700","price":"45900","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-217","expiry":"2028-03-31","brand":"SEASPIMEX","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ca-ngu-dai-duong-ngam-dau-seaspimex-hop-185g_4360b78b-dd63-4783-a789-7db9487c06ad-og.jpg","attributes":null},{"name":"Lá Kim tẩm dầu Ô Liu Miwon 10g","category":"Thực Phẩm Khô","unit":"Lốc, Lô, Lố","sku":"10181042LOC","barcode":"8935304200219","cost":"22400","price":"28000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-218","expiry":"2027-12-31","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2023/03/la-kim-tam-dau-o-liu-miwon-10g-20230322041808.jpg","attributes":null},{"name":"Lốc 4 gói xốt gia vị hoàn chỉnh gà chiên nước mắm Chin-su gói 70g","category":"Thực Phẩm Khô","unit":"Gói 4","sku":"10624151G4","barcode":"8936136163079","cost":"23200","price":"29000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-219","expiry":"2027-12-31","brand":"CHIN-SU","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10624151-20241117095010.jpg","attributes":null},{"name":"Ngũ cốc ăn sáng Koko Krunch Nestlé hộp 170g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10015554HOP","barcode":"4800361002851","cost":"56400","price":"70500","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-220","expiry":"2028-10-31","brand":"KRUNCH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428257567010015554-hop-sua-chua-uong-lon-vi-vi-dou-kun-loc-4-hop-x-180ml-og.jpg","attributes":null},{"name":"Sườn non lúa mạch chay An Nhiên 150g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10327437G1","barcode":"8936093330279","cost":"59800","price":"74800","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-221","expiry":"2028-06-30","brand":"AN NHIÊN","image":"","attributes":null},{"name":"Rong biển trộn cơm Phúc Thịnh Food gói 50g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10401841G1","barcode":"8809178819504","cost":"40000","price":"50000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-222","expiry":"2028-03-31","brand":"PHÚC THỊNH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/rong-bien-tron-com-phuc-thinh-food-goi-50g.jpg","attributes":null},{"name":"Ngũ cốc Bakalland Muesli 5 Nuts & Honey gói 300g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10615403G1","barcode":"5900749610353","cost":"98700","price":"123400","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-223","expiry":"2028-06-30","brand":"BAKALLAND","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428576398110615403-g1-kem-chong-nang-the-thao-banana-boat-spf110-90ml-og.jpg","attributes":null},{"name":"Rong biển giòn trộn gia vị Daesang Miwon 50g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10327450G1","barcode":"8801052022215","cost":"61200","price":"76500","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-224","expiry":"2028-10-31","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428180137910327450-g1-sot-spaghet-huong-toi-nuong-miwon-lo-300g-og.jpg","attributes":null},{"name":"Rong nho Tasami 100g 20g*5 gói","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10141469HOP","barcode":"8938535472035","cost":"61700","price":"77100","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-225","expiry":"2028-03-31","brand":"TASAMI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/rong-nho-tasami-100g-20g5-goi-20221007080830-og.jpg","attributes":null},{"name":"Bột bánh xèo Meizan 400g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10326501G1","barcode":"8938509627058","cost":"16200","price":"20200","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-226","expiry":"2028-06-30","brand":"MEIZAN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/05/bot-bxmoi-20230526085051.png","attributes":null},{"name":"Tôm nõn khô hộp 200g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10605776HOP","barcode":"8936085660469","cost":"185600","price":"232000","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-227","expiry":"2028-06-30","brand":"NATUR FISH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/888cfb3c-d711-43c1-b91a-c78469ba2620_20210916025751-og.jpg","attributes":null},{"name":"Cá ngừ Tuna VN xốt cà chua 160g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10142189HOP","barcode":"8936197490152","cost":"20700","price":"25900","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-228","expiry":"2028-06-30","brand":"TUNA VIỆT NAM","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10142189-a-20241108074051.jpg","attributes":null},{"name":"Tảo biển Mini Type Godbawee gói 8 x 2g","category":"Thực Phẩm Khô","unit":"Gói 8","sku":"10010263G8","barcode":"8809146900043","cost":"32700","price":"40900","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-229","expiry":"2028-06-30","brand":"GODBAWEE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/godbae-_11zon-20230817094913.jpeg","attributes":null},{"name":"Bơ đậu phộng Golden Farm mịn lọ 340g","category":"Thực Phẩm Khô","unit":"Lọ","sku":"10007599LO","barcode":"8935118306114","cost":"56000","price":"70000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-230","expiry":"2028-06-30","brand":"GOLDEN FARM","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428418126110007599-lo--xot-salad-mo-rang-golden-farm-chai-250ml-og.jpg","attributes":null},{"name":"Rong biển Green World gói 20g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10010260G1","barcode":"8936026320018","cost":"44100","price":"55100","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-231","expiry":"2028-10-31","brand":"GREEN WORLD","image":"","attributes":null},{"name":"Đậu xanh bóc vỏ  Thu Dung gói 500g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10010324G1","barcode":"8936216770296","cost":"34800","price":"43500","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-232","expiry":"2028-03-31","brand":"THU DUNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/dau-xanh-boc-vo-thu-dung-goi-500g.jpg","attributes":null},{"name":"Ngũ cốc Bakalland Muesli 5 Grains Cranberry & Honey gói 300g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10615405G1","barcode":"5900749613309","cost":"98700","price":"123400","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-233","expiry":"2028-10-31","brand":"BAKALLAND","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428576379210615405-g1-xou-mai-tum-bamboo-gui-300g-og.jpg","attributes":null},{"name":"Sương sáo đen 3K gói 50g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10014400G1","barcode":"8936004886895","cost":"13300","price":"16600","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-234","expiry":"2028-06-30","brand":"3K","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428624129110014400-g1-729-ba-ve-trung-gà-ta-quo-gio-10-qua-og.jpg","attributes":null},{"name":"Rong nho sốt mè rang Tasami 35g*5","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10141471HOP","barcode":"8938535472042","cost":"84800","price":"106000","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-235","expiry":"2028-10-31","brand":"TASAMI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/rong-nho-sot-me-rang-tasami-35g5-20221007080828-og.jpg","attributes":null},{"name":"Gạo giống Nhật Bảo Minh túi 5kg","category":"Thực Phẩm Khô","unit":"Gói","sku":"10009734G1","barcode":"8936029710182","cost":"136000","price":"170000","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-236","expiry":"2028-06-30","brand":"BẢO MINH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428573497410009734-g1-gao-thoi-lan-sua-bao-minh-tyi-5kg-og.jpg","attributes":null},{"name":"Gạo Ngọc Nương lúa tôm ST25 5Kg","category":"Thực Phẩm Khô","unit":"Gói","sku":"10141515G1","barcode":"8934954012753","cost":"144700","price":"180900","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-237","expiry":"2027-12-31","brand":"NGỌC NƯƠNG","image":"","attributes":null},{"name":"Cá nục sốt cà Three Lady Cooks lon 155g","category":"Thực Phẩm Khô","unit":"Lon","sku":"10007531LON","barcode":"8938501141019","cost":"17200","price":"21500","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-238","expiry":"2028-06-30","brand":"THREE LADY COOKS","image":"https://s3-hcmc02.higiocloud.vn/images/2022/three-lady-cooks-ca-nuc-sot-ca-155g-t100_a9db1b7b-c37c-464b-aa9d-9cbe6bad4bc9-og.jpg","attributes":null},{"name":"Lá rong biển cuốn cơm Ottogi 20g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10616889G1","barcode":"8809448390375","cost":"42900","price":"53600","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-239","expiry":"2028-06-30","brand":"OTOKI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/la-rong-bien-cuon-com-ottogi-20g.jpg","attributes":null},{"name":"Bột chiên xù Miwon gói 100g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10008569G1","barcode":"8935036210050","cost":"11900","price":"14900","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-240","expiry":"2028-10-31","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428182052510008569-g1-lo-kim-cuon-com-miwon-gui-10g-og.jpg","attributes":null},{"name":"Yến mạch nguyên chất ăn liền Xuân An 800g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10223984HOP","barcode":"8936081293128","cost":"119200","price":"149000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-241","expiry":"2028-06-30","brand":"XUÂN AN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10223984-20230831064822.jpg","attributes":null},{"name":"Rong biển giòn trộn khô gà Miwon gói 30g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10141362G1","barcode":"8935304200769","cost":"34300","price":"42900","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-242","expiry":"2028-03-31","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/miwon-rong-bien-gion-tron-kho-ga-30g-t30_78fb6006-c8c4-4fd9-9057-128402aab1b1-og.jpg","attributes":null},{"name":"Tảo Mi Yuk Godbawee 50g*36","category":"Thực Phẩm Khô","unit":"Gói","sku":"10224000G1","barcode":"8809014625948","cost":"47800","price":"59800","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-243","expiry":"2027-12-31","brand":"GODBAWEE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/tao-mi-yuk-godbawee-50g36-20221007080823-og.jpg","attributes":null},{"name":"Rong biển Hàn Quốc Miwon gói 50g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10010280G1","barcode":"8801052008226","cost":"53000","price":"66200","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-244","expiry":"2028-06-30","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/miwon-rong-bien-han-quoc-goi-50g_2e4fc346-e292-40fd-975b-8ca3d87f42bc-og.jpg","attributes":null},{"name":"Bột mì đa dụng Meizan gói 500g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10010026G1","barcode":"66631653","cost":"11600","price":"14500","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-245","expiry":"2028-03-31","brand":"MEIZAN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/05/bmdd_mz_500g-20230525103450.png","attributes":null},{"name":"Rong biển Bibigo vị truyền thống 5g/4g","category":"Thực Phẩm Khô","unit":"Gói 3","sku":"10234338G3","barcode":"8935297101166","cost":"26500","price":"33100","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-246","expiry":"2027-12-31","brand":"BIBIGO","image":"","attributes":null},{"name":"Bột chiên gà giòn Miwon gói 70g","category":"Thực Phẩm Khô","unit":"Gói","sku":"10234347G1","barcode":"8935036251251","cost":"9500","price":"11900","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-247","expiry":"2028-10-31","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/bot-chien-ga-gion-miwon-goi-70g_47116dc4-0487-4610-a5ca-3d71ff643818-og.jpg","attributes":null},{"name":"Pate thịt heo Vissan hộp 170g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10007363HOP","barcode":"8934572000019","cost":"26900","price":"33600","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-248","expiry":"2028-06-30","brand":"VISSAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/pate-thit-heo-vissan-hop-170g_f2079f52-240f-4bdc-a8fc-9b131b5c261d-og.jpg","attributes":null},{"name":"Tảo biển Godbawee gói 3 x 15g","category":"Thực Phẩm Khô","unit":"Gói 3","sku":"10010284G3","barcode":"8809146900081","cost":"37300","price":"46600","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-249","expiry":"2028-10-31","brand":"GODBAWEE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/tao-bien-godbawee-goi-3-x-15g_d453dab6-8aac-4993-ad06-d44a7ae8181f-og.jpg","attributes":null},{"name":"Khô cá thiều ăn liền An Vĩnh 100g","category":"Thực Phẩm Khô","unit":"Hộp","sku":"10053604HOP","barcode":"8936024471309","cost":"65600","price":"82000","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-250","expiry":"2028-03-31","brand":"AN VĨNH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428590737610053604-hop-tum-khu-an-vinh-100g-og.jpg","attributes":null},{"name":"Bánh xếp Hàn Quốc Bibigo nhân thịt và bắp 175g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10605331G1","barcode":"8934717401367","cost":"28000","price":"35000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-251","expiry":"2027-02-28","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-xep-han-quoc-bibigo-nhan-thit-va-bap-175g_869827cf-a2e8-45fd-bb2d-29978e2b4c87-og.jpg","attributes":null},{"name":"Chả giò da xốp tôm thịt Cầu Tre gói 400g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10170216G1","barcode":"8934717264474","cost":"61500","price":"76900","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-252","expiry":"2027-04-30","brand":"CẦU TRE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/162520175530810170216-g1-cha-gio-da-xop-tom-thit-cau-tre-400g-20230816065841.jpg","attributes":null},{"name":"Nước lẩu nấm Icook Ashima gói 1L","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10006637G1","barcode":"8935238600086","cost":"100800","price":"126000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-253","expiry":"2027-02-28","brand":"ICOOK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/nuoc-lau-nam-icook-ashima-goi-1l-20221007080827-og.jpg","attributes":null},{"name":"Phô mai que Đôi Đũa Vàng khay 300g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10006880KH","barcode":"8936005871562","cost":"94200","price":"117700","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-254","expiry":"2027-06-30","brand":"ĐÔI ĐŨA VÀNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428477451010006880-kh-dau-do-hat-nho-donavi-gui-200g-og.jpg","attributes":null},{"name":"Ba chỉ bò mỹ cắt cuộn chấm sốt sukiyaki Orifood khay 500g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10170321KH","barcode":"8935271700163","cost":"156200","price":"195300","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-255","expiry":"2027-04-30","brand":"ORIFOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ba-chi-bo-my-cat-cuon-cham-sot-sukiyaki-orifood-khay-500g_9ebde064-3004-4617-ae12-e18e9c44a575-og.jpg","attributes":null},{"name":"Chả ram tôm đất Bình Định (size to) 500g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10282453KH","barcode":"8936085660919","cost":"127200","price":"159000","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-256","expiry":"2027-04-30","brand":"NATUR FISH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ntf-cha-ram-tom-dat-binh-dinh-dl-kh-500g_2bdc210f-d657-4548-81fe-03e3cfb69df6-og.jpg","attributes":null},{"name":"Bánh xếp Hàn Quốc Bibigo nhân hải sản 350g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10605332G1","barcode":"8934717401336","cost":"53200","price":"66500","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-257","expiry":"2027-04-30","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10605332-20230825104403.jpg","attributes":null},{"name":"Cá viên Kitkool 200g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10183332G1","barcode":"8936216433146","cost":"29500","price":"36900","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-258","expiry":"2027-06-30","brand":"KITKOOL","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ca-vien-kitkool-200g.png","attributes":null},{"name":"Thanh cua surimi Mayumi gói 500g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10006914G1","barcode":"8936019920096","cost":"119900","price":"149900","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-259","expiry":"2027-04-30","brand":"MAYUMI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/thanh-cua-surimi-mayumi-goi-500g-20221007080738-og.jpg","attributes":null},{"name":"Que Surimi Kani Supreme hương cua gói 250g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10006482G1","barcode":"8850524100012","cost":"76000","price":"95000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-260","expiry":"2027-04-30","brand":"KANI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/que-surimi-kani-supreme-huong-cua-goi-250g-20221007080926-og.jpg","attributes":null},{"name":"Chả ốc Hoa Doanh 200g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10242386G1","barcode":"8936219600347","cost":"32000","price":"40000","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-261","expiry":"2027-04-30","brand":"HOA DOANH","image":"","attributes":null},{"name":"Khoai tây cắt thẳng Straight Cut Farm Best  1kg","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10182880G1","barcode":"8906078780900","cost":"67800","price":"84700","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-262","expiry":"2027-02-28","brand":"NOBRAND","image":"https://s3-hcmc02.higiocloud.vn/images/2022/khoai-tay-cat-thang-straight-cut-farm-best-1kg.jpg","attributes":null},{"name":"Giò lụa Vissan cây 250g","category":"Thực Phẩm Đông Lạnh","unit":"Cái","sku":"10005941CAI","barcode":"8934572170514","cost":"46700","price":"58400","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-263","expiry":"2027-02-28","brand":"VISSAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427259338710005941-cai-giu-lua-vissan-coy-500g-og.png","attributes":null},{"name":"Giò bò Vissan cây 500g","category":"Thực Phẩm Đông Lạnh","unit":"Cái","sku":"10005928CAI","barcode":"8934572194541","cost":"114600","price":"143300","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-264","expiry":"2027-04-30","brand":"VISSAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/gio-bo-vissan-cay-500g.jpg","attributes":null},{"name":"Tôm thịt 51/70  Đôi Đũa Vàng khay 252g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10006472KH","barcode":"8936005870664","cost":"114400","price":"143000","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-265","expiry":"2027-04-30","brand":"ĐÔI ĐŨA VÀNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/10203789066270-og.jpg","attributes":null},{"name":"Bánh xếp Hàn Quốc Bibigo nhân thịt gói 175g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10600789G1","barcode":"8934717401305","cost":"28000","price":"35000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-266","expiry":"2027-06-30","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-xep-han-quoc-bibigo-nhan-thit-goi-175g_60416c72-9f48-4863-b1e1-153a311e0072-og.jpg","attributes":null},{"name":"Pizza Đôi Đũa Vàng nhân hải sản hộp 350g","category":"Thực Phẩm Đông Lạnh","unit":"Hộp","sku":"10006946HOP","barcode":"8936005872200","cost":"88600","price":"110700","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-267","expiry":"2027-06-30","brand":"ĐÔI ĐŨA VÀNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/pizza-doi-dua-vang-nhan-hai-san-hop-350g-20221007080805-og.jpg","attributes":null},{"name":"Tôm thịt Thaibifood size 31/40 khay 450g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10006508KH","barcode":"8938505270074","cost":"125800","price":"157300","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-268","expiry":"2027-02-28","brand":"THABIFOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2022/40-khay-450g-20221007080806-og.jpg","attributes":null},{"name":"Há cảo mini Thực Phẩm Cầu Tre gói 500g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10006560G1","barcode":"8934717271236","cost":"63000","price":"78800","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-269","expiry":"2027-04-30","brand":"CẦU TRE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10006560-20230928084031.png","attributes":null},{"name":"Giò lụa  hảo hạng 300g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10183518G1","barcode":"8936034876200","cost":"44000","price":"55000","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-270","expiry":"2027-02-28","brand":"MEAT DELI","image":"","attributes":null},{"name":"Giò bò đặc biệt Vissan cây 500g","category":"Thực Phẩm Đông Lạnh","unit":"Cái","sku":"10006004CAI","barcode":"8934572243546","cost":"125300","price":"156600","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-271","expiry":"2027-02-28","brand":"VISSAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427259734310006004-cai-giu-hoa-vissan-coy-500g-og.png","attributes":null},{"name":"Thịt nghêu Lenger 200g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10140828G1","barcode":"8938508698608","cost":"58400","price":"73000","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-272","expiry":"2027-06-30","brand":"LENGER","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428239570310140828-g1-thung-24-gui-sua-chua-uong-kun-love'in-farm-huong-cam-110ml-og.jpg","attributes":null},{"name":"Khoai tây cắt sợi Shoestring Farm Best 1kg","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10182879G1","barcode":"8906078780894","cost":"68400","price":"85500","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-273","expiry":"2027-02-28","brand":"NOBRAND","image":"https://s3-hcmc02.higiocloud.vn/images/2022/khoai-tay-cat-soi-shoestring-farm-best-1kg.jpg","attributes":null},{"name":"Há cảo tôm cua Thực Phẩm Cầu Tre gói 500g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10006558G1","barcode":"8934717273018","cost":"54400","price":"68000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-274","expiry":"2027-04-30","brand":"CẦU TRE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428525076010006558-g1-chà-bung-co-hoi-chà-bung-viet-100g-og.jpg","attributes":null},{"name":"Bánh xếp kiểu Hàn Quốc Bibigo nhân hải sản gói 175g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10600788G1","barcode":"8934717401343","cost":"29600","price":"37000","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-275","expiry":"2027-02-28","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-xep-kieu-han-quoc-bibigo-nhan-hai-san-goi-175g_ad5cc8a0-fd6c-4b68-914a-e80994eb649a-og.jpg","attributes":null},{"name":"Tôm thịt THABIFOOD size 8/12 khay 450g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10006505KH","barcode":"8938505270043","cost":"188700","price":"235900","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-276","expiry":"2027-02-28","brand":"THABIFOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427319320710006505-kh-thach-an-cao-bang-bonh-nau-200g-og.jpg","attributes":null},{"name":"Bánh xếp nhân thịt và bắp CJ Foods  350g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10605333G1","barcode":"8934717401350","cost":"52000","price":"65000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-277","expiry":"2027-06-30","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10605333-20230928090722.png","attributes":null},{"name":"Nem chua Hà Nội Foods vỉ 200g","category":"Thực Phẩm Đông Lạnh","unit":"VỈ","sku":"10306489VI","barcode":"8938509863401","cost":"31900","price":"39900","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-278","expiry":"2027-06-30","brand":"HÀ NỘI FOODS","image":"https://s3-hcmc02.higiocloud.vn/images/2022/nem-chua-ha-noi-foods-vi-200g.jpg","attributes":null},{"name":"Bò viên Thaibifood túi 500g","category":"Thực Phẩm Đông Lạnh","unit":"Gói","sku":"10007062G1","barcode":"66601120","cost":"68700","price":"85900","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-279","expiry":"2027-02-28","brand":"THABIFOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2022/bo-vien-thaibifood-tui-500g-20221007080824-og.png","attributes":null},{"name":"Lõi vai bò lúc lắc Orifood 275g","category":"Thực Phẩm Đông Lạnh","unit":"Khay","sku":"10183805KH","barcode":"8936210570496","cost":"172800","price":"216000","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-280","expiry":"2027-02-28","brand":"ORIFOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/orifood-loi-vai-bo-luc-lac-275g-20230727063949.jpg","attributes":null},{"name":"Dầu hào Maggi chai 350g","category":"Gia vị","unit":"Chai","sku":"10008707CHA","barcode":"8934804004044","cost":"21100","price":"26400","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-281","expiry":"2027-12-31","brand":"MAGGI","image":"https://s3-hcmc02.higiocloud.vn/images/2025/09/10008707-maggi-dau-hao-chai-350g-20250920110906.png","attributes":null},{"name":"Hạt nêm Aji-ngon gói 400g","category":"Gia vị","unit":"Gói","sku":"10009041G1","barcode":"8935039508222","cost":"26300","price":"32900","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-282","expiry":"2028-03-31","brand":"AJI-NGON","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10009041-20230825084854.png","attributes":null},{"name":"Tương ớt Cholimex chai 2,1kg","category":"Gia vị","unit":"Chai","sku":"10008739CHA","barcode":"8934637011547","cost":"59100","price":"73900","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-283","expiry":"2028-06-30","brand":"CHOLIMEX","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/162428517270910008739-cha-dau-hao-miwon-chungjungone-chai-260g-20230817072646.jpg","attributes":null},{"name":"Đường phèn Biên Hòa gói 500g","category":"Gia vị","unit":"Gói","sku":"10009244G1","barcode":"66632578","cost":"31400","price":"39200","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-284","expiry":"2027-12-31","brand":"BIÊN HÒA","image":"https://s3-hcmc02.higiocloud.vn/images/2025/04/10009244-20250422033948.png","attributes":null},{"name":"Dầu mè Tường An chai 400ml","category":"Gia vị","unit":"Chai","sku":"10010158CHA","barcode":"8936035100250","cost":"51200","price":"64000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-285","expiry":"2027-12-31","brand":"TƯỜNG AN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/dau-me-tuong-an-chai-400ml_68ced70f-bd5c-4cce-99d9-ea4105c6f0a2-og.jpg","attributes":null},{"name":"Kewpie Xốt Mayonnaise 1/2  Ít Béo 300g","category":"Gia vị","unit":"Chai","sku":"10008912CHA","barcode":"8936066340120","cost":"44200","price":"55300","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-286","expiry":"2027-12-31","brand":"KEWPIE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428325752410008912-cha-kho-qua-don-thit-400g-og.jpg","attributes":null},{"name":"Hạt nêm Knorr thịt thăn xương ống và tủy gói 1.2Kg","category":"Gia vị","unit":"Gói","sku":"10009077G1","barcode":"8934707030782","cost":"84800","price":"106000","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-287","expiry":"2028-03-31","brand":"KNORR","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/10009077-20230404041333.jpg","attributes":null},{"name":"Tương ớt đặc biệt cay Nam Dương chai 250g","category":"Gia vị","unit":"Chai","sku":"10327431CHA","barcode":"8936134362054","cost":"10200","price":"12700","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-288","expiry":"2028-06-30","brand":"NAM DƯƠNG","image":"https://s3-hcmc02.higiocloud.vn/images/2023/05/to-dac-biet-cay-250g-20230526073724.png","attributes":null},{"name":"Sa tế tôm ngon Thuận Phát lọ 85g","category":"Gia vị","unit":"Hộp","sku":"10008577HOP","barcode":"8934712700069","cost":"9800","price":"12300","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-289","expiry":"2028-03-31","brand":"THUẬN PHÁT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/thuan-phat-sa-te-tom-ngon-lo-85g-20230727064601.jpg","attributes":null},{"name":"Bột ngọt (mì chính) Ajinomoto gói 454g","category":"Gia vị","unit":"Gói","sku":"10008598G1","barcode":"8935039500509","cost":"29400","price":"36800","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-290","expiry":"2027-12-31","brand":"AJINOMOTO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428595182010008598-g1-gia-vi-nom-san-byn-bu-hue-aji-quick-59g-og.jpg","attributes":null},{"name":"Tương ớt Chin-su chai eo 500g","category":"Gia vị","unit":"Chai","sku":"10180851CHA","barcode":"8936136161143","cost":"27400","price":"34300","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-291","expiry":"2028-10-31","brand":"CHIN-SU","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10180851-20241117094213.jpg","attributes":null},{"name":"Nước mắm Cá Cơm Thuận Phát 40N chai 490ml","category":"Gia vị","unit":"Chai","sku":"10603568CHA","barcode":"8934712700991","cost":"42200","price":"52800","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-292","expiry":"2027-12-31","brand":"THUẬN PHÁT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/thuan-phat-nuoc-mam-ca-com-40n-490ml-t12_468d8f61-9a75-4053-a19c-a21f7ac55fc2-og.jpg","attributes":null},{"name":"Nước chấm mè rang Kewpie chai 180ml","category":"Gia vị","unit":"Chai","sku":"10009101CHA","barcode":"8936066340458","cost":"18200","price":"22700","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-293","expiry":"2027-12-31","brand":"KEWPIE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10009101-min-20230915062555.png","attributes":null},{"name":"Dầu hướng dương Mamrukovskoe 1000ml","category":"Gia vị","unit":"Chai","sku":"10619545CHA","barcode":"4607070200031","cost":"73000","price":"91200","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-294","expiry":"2028-10-31","brand":"MAMRUKO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428218657110619545-cha-mang-dang-dac-san-kim-bui-gui-500g-og.jpg","attributes":null},{"name":"Nước chấm tỏi ớt Lý Sơn Nam Ngư 300ml","category":"Gia vị","unit":"Chai","sku":"10142201CHA","barcode":"8936136167930","cost":"28800","price":"36000","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-295","expiry":"2027-12-31","brand":"NAM NGƯ","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/sa2b8c253effc4127a6258c5a051197c8a-20230727045132.jpg","attributes":null},{"name":"Nước mắm nhĩ chính hiệu Phú Quốc 35 độ đạm Thanh Hà chai 520ml","category":"Gia vị","unit":"Chai","sku":"10009168CHA","barcode":"8934851503590","cost":"89600","price":"112000","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-296","expiry":"2028-03-31","brand":"THANH HÀ","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10009168-min-20230915062700.png","attributes":null},{"name":"Bột ngọt (mì chính) Miwon gói 454g","category":"Gia vị","unit":"Gói","sku":"10008562G1","barcode":"8935036200044","cost":"25000","price":"31300","tax":"8","opening":"65","minimum":"15","lot":"LOT-GV-297","expiry":"2027-12-31","brand":"MIWON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/miwon-bot-ngot-mi-chinh-goi-454g_2b0dfacb-b815-435d-8b34-572df50f0189-og.jpg","attributes":null},{"name":"Dầu ăn dinh dưỡng Marvela Tường An chai 1L","category":"Gia vị","unit":"Chai","sku":"10141132CHA","barcode":"8936035102186","cost":"49500","price":"61900","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-298","expiry":"2028-06-30","brand":"MARVELA","image":"https://s3-hcmc02.higiocloud.vn/images/2022/dau-an-dinh-duong-marvela-tuong-an-chai-1l_cb5c16cf-c4c9-4342-b8cd-8151e737396d-og.jpg","attributes":null},{"name":"Dầu hào chay Maggi từ nấm hương chai 350g","category":"Gia vị","unit":"Chai","sku":"10141888CHA","barcode":"8934804043876","cost":"27000","price":"33700","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-299","expiry":"2027-12-31","brand":"MAGGI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/magi-nam-huong-20230926024935.png","attributes":null},{"name":"Xốt mayonnaise Aji-mayo tuýp 130g","category":"Gia vị","unit":"Tuýp","sku":"10008607TUY","barcode":"8935039510799","cost":"21700","price":"27100","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-300","expiry":"2028-10-31","brand":"AJI-MAYO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10008607-min-20230915062320.png","attributes":null},{"name":"Nước mắm hương cá hồi Chin-su chai 500ml","category":"Gia vị","unit":"Chai","sku":"10008681CHA","barcode":"8936136163512","cost":"39200","price":"49000","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-301","expiry":"2028-10-31","brand":"CHIN-SU","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10008681-20241108071400.jpg","attributes":null},{"name":"Dầu hào chay Maggi từ nấm hương chai 820g","category":"Gia vị","unit":"Chai","sku":"10141889CHA","barcode":"8934804043890","cost":"50700","price":"63400","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-302","expiry":"2027-12-31","brand":"MAGGI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/06/maggi-dau-hao-nam-huong-820gr-t12_9b63a207-a24b-45bd-9080-082ac1e4f071-og-removebg-preview-20230614073854.png","attributes":null},{"name":"Đường vàng Biên Hòa thiên nhiên 1kg","category":"Gia vị","unit":"Gói","sku":"10401819G1","barcode":"8935015513189","cost":"30600","price":"38300","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-303","expiry":"2028-10-31","brand":"BIÊN HÒA","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10401819-20230911041458.png","attributes":null},{"name":"Nước mắm Phú Quốc Ông Kỳ 35 độ đạm chai 525ml","category":"Gia vị","unit":"Chai","sku":"10009551CHA","barcode":"8938509983024","cost":"95900","price":"119900","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-304","expiry":"2027-12-31","brand":"ÔNG KỲ","image":"https://s3-hcmc02.higiocloud.vn/images/2022/nuoc-mam-phu-quoc-ong-ky-35-do-dam-chai-525ml.jpg","attributes":null},{"name":"Dầu đậu nành Meizan 1L","category":"Gia vị","unit":"Chai","sku":"10010075CHA","barcode":"8934988021530","cost":"43100","price":"53900","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-305","expiry":"2028-03-31","brand":"MEIZAN","image":"https://s3-hcmc02.higiocloud.vn/images/2026/01/10010075_sbo-1l_00-20260118233159.png","attributes":null},{"name":"Dầu ăn Tường An chai 1 lít","category":"Gia vị","unit":"Chai","sku":"10010151CHA","barcode":"8936035100038","cost":"40700","price":"50900","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-306","expiry":"2028-03-31","brand":"TƯỜNG AN","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10010151-20241109111039.jpg","attributes":null},{"name":"Dầu hào Maggi chai 820g","category":"Gia vị","unit":"Chai","sku":"10008709CHA","barcode":"8934804004068","cost":"44500","price":"55600","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-307","expiry":"2028-06-30","brand":"MAGGI","image":"https://s3-hcmc02.higiocloud.vn/images/2025/09/10008709-maggi-dau-hao-chai-820g-20250920111436.png","attributes":null},{"name":"Nước xốt phô mai cay Kewpie chai 210ml","category":"Gia vị","unit":"Chai","sku":"10009535CHA","barcode":"8936066340816","cost":"46700","price":"58400","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-308","expiry":"2028-06-30","brand":"KEWPIE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428326143310009535-cha-sot-mayonnaise-kewpie-gui-300g-og.jpg","attributes":null},{"name":"Nước mắm Phú Quốc Thanh Quốc chai 520ml","category":"Gia vị","unit":"Chai","sku":"10009065CHA","barcode":"8936058430044","cost":"109000","price":"136300","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-309","expiry":"2028-10-31","brand":"THANH QUỐC","image":"https://s3-hcmc02.higiocloud.vn/images/2022/nuoc-mam-phu-quoc-thanh-quoc-chai-520ml.png","attributes":null},{"name":"Nước mắm Chin Su cao cấp biển đông khẩu vị Nhật 500m","category":"Gia vị","unit":"Chai","sku":"10142073CHA","barcode":"8936136166858","cost":"81600","price":"102000","tax":"8","opening":"25","minimum":"15","lot":"LOT-GV-310","expiry":"2027-12-31","brand":"CHIN-SU","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10142073-20241117094535.jpg","attributes":null},{"name":"Tương ớt chua ngọt Cholimex PET 2.1kg","category":"Gia vị","unit":"Chai","sku":"10008692CHA","barcode":"66601327","cost":"58400","price":"73000","tax":"8","opening":"80","minimum":"15","lot":"LOT-GV-311","expiry":"2028-03-31","brand":"CHOLIMEX","image":"https://s3-hcmc02.higiocloud.vn/images/2022/tuong-ot-chua-ngot-cholimex-pet-2.1kg","attributes":null},{"name":"Bột Canh 14%  Vifon gói 900g","category":"Gia vị","unit":"Gói","sku":"10141401G1","barcode":"8935311120685","cost":"19800","price":"24700","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-312","expiry":"2028-10-31","brand":"VIFON","image":"https://s3-hcmc02.higiocloud.vn/images/2022/vifon-bot-canh-14-900g-t12_a0a3db8e-1cee-4515-8282-66896fea3a5d-og.jpg","attributes":null},{"name":"Dầu thực vật Cái Lân tinh luyện chai 2L","category":"Gia vị","unit":"Chai","sku":"10010080CHA","barcode":"8934988030037","cost":"88600","price":"110700","tax":"8","opening":"30","minimum":"15","lot":"LOT-GV-313","expiry":"2028-10-31","brand":"CÁI LÂN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/dau-thuc-vat-cai-lan-tinh-luyen-chai-2l.jpg","attributes":null},{"name":"Đường đen nữ hoàng Biên Hòa gói 1kg","category":"Gia vị","unit":"Gói","sku":"10627913G1","barcode":"8935015513585","cost":"46200","price":"57700","tax":"8","opening":"40","minimum":"15","lot":"LOT-GV-314","expiry":"2028-10-31","brand":"BIÊN HÒA","image":"https://s3-hcmc02.higiocloud.vn/images/2025/04/10627913-20250423021705.png","attributes":null},{"name":"Dầu đậu nành Meizan 2L","category":"Gia vị","unit":"Chai","sku":"10010076CHA","barcode":"8934988021547","cost":"87900","price":"109900","tax":"8","opening":"50","minimum":"15","lot":"LOT-GV-315","expiry":"2028-10-31","brand":"MEIZAN","image":"https://s3-hcmc02.higiocloud.vn/images/2026/01/10010076_sbo-2l_00-20260119035143.png","attributes":null},{"name":"Xúc xích phô mai LC Food 200g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10183841G1","barcode":"8938529985930","cost":"52800","price":"66000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-316","expiry":"2027-04-30","brand":"LC FOOD","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/lc-food-xuc-xich-pho-mai-200g-20230727063835.jpg","attributes":null},{"name":"Thạch đen trân châu Thạch An ly 280g","category":"Thực Phẩm Chế Biến","unit":"Ly","sku":"10283812LY","barcode":"8936094510298","cost":"16800","price":"21000","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-317","expiry":"2027-04-30","brand":"THẠCH AN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/02/thach-den-tran-chau-thach-an-ly-280g.jpg","attributes":null},{"name":"Kim chi cải thảo cây ÔNG KIM'S gói 1kg","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10006083G1","barcode":"8938500649097","cost":"77400","price":"96700","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-318","expiry":"2027-04-30","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/kim-chi-cai-thao-cay-ong-kim-s-goi-1kg_d858c007-137a-4b5a-b568-8f8c7d46a4d1-og.jpg","attributes":null},{"name":"Xúc Xích Hanns  xông khói tự nhiên 200g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10184154G1","barcode":"8936034876316","cost":"23800","price":"29800","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-319","expiry":"2027-06-30","brand":"PONNIE","image":"","attributes":null},{"name":"Chân gà vị mật ong Chef Biggy 30g","category":"Thực Phẩm Chế Biến","unit":"Cái","sku":"10282438CAI","barcode":"2050000821608","cost":"8600","price":"10800","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-320","expiry":"2027-02-28","brand":"CHEF BIGGY","image":"","attributes":null},{"name":"Xúc xích Hotdog Đức Việt gói 200g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005635G1","barcode":"8935101604883","cost":"21200","price":"26500","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-321","expiry":"2027-02-28","brand":"ĐỨC VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/xuc-xich-hotdog-duc-viet-goi-200g-20221007080845-og.jpg","attributes":null},{"name":"Bánh bao nhân xíu mại Phú Mỹ Bakery 300g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10007175G1","barcode":"66632552","cost":"30200","price":"37800","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-322","expiry":"2027-04-30","brand":"PHÚ MỸ BAKERY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-bao-nhan-xiu-mai-phu-my-bakery-300g-20221014063339-og.jpg","attributes":null},{"name":"Xúc xích heo Vissan gòi 90g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005653G1","barcode":"8934572174413","cost":"8600","price":"10800","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-323","expiry":"2027-06-30","brand":"VISSAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/xuc-xich-heo-vissan-goi-90g-20221007080659-og.jpg","attributes":null},{"name":"Bánh bao Malai xíu mại trứng cút 6 cái 300g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10007185G1","barcode":"66632562","cost":"28200","price":"35300","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-324","expiry":"2027-02-28","brand":"MALAI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/10007185-malai-banh-bao-xiu-mai-trung-cut-6-cai-300gr.jpg","attributes":null},{"name":"Bánh Dorayaki Marukyo trà xanh 310g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10606807G1","barcode":"4902752161106","cost":"115900","price":"144900","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-325","expiry":"2027-02-28","brand":"MARUKYO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/02/banh-marukyo-dorayaki-tra-xanh-310g.jpg","attributes":null},{"name":"Xúc xích ăn liền Đức Việt Handy vị bò gói 105g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10182355G1","barcode":"8935101607129","cost":"8300","price":"10400","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-326","expiry":"2027-06-30","brand":"ĐỨC VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/duc-viet-handy-xx-an-lien-vi-bo-g105g_7ca6fe5d-7a96-4482-9219-2271e8b2906a-og.jpg","attributes":null},{"name":"Bánh tráng mắm ruốc Vị gói 125g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10240211G1","barcode":"8938530880002","cost":"23000","price":"28800","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-327","expiry":"2027-04-30","brand":"VỊ 2G","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427286233110240211-g1-dau-hu-trung-vi-nguyan-gui-1400g-og.jpg","attributes":null},{"name":"Chân gà nhất tâm trắng Hey Yo 40g","category":"Thực Phẩm Chế Biến","unit":"Cái","sku":"10183426CAI","barcode":"8938545001041","cost":"9000","price":"11300","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-328","expiry":"2027-04-30","brand":"HEY YO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/02/chan-ga-nhat-tam-trang-hey-yo-40g.png","attributes":null},{"name":"Bánh pía trứng Bảo Minh gói 300g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10229623G1","barcode":"8936017569426","cost":"52400","price":"65500","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-329","expiry":"2027-06-30","brand":"BẢO MINH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428573595010229623-g1-gao-bao-minh-st25-thom-thuong-hang-tyi-3kg-og.jpg","attributes":null},{"name":"Xúc xích Ponnie dinh dưỡng thịt heo 4*70g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10183061G1","barcode":"8936034875708","cost":"28400","price":"35500","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-330","expiry":"2027-06-30","brand":"PONNIE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/10183061-g1.jpg","attributes":null},{"name":"Lạp xưởng Vissan gói 500g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10007405G1","barcode":"8934572290540","cost":"91000","price":"113700","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-331","expiry":"2027-04-30","brand":"VISSAN","image":"","attributes":null},{"name":"Xúc xích Pari Đức Việt gói 500g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10321381G1","barcode":"8935101605989","cost":"55600","price":"69500","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-332","expiry":"2027-04-30","brand":"ĐỨC VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428456204510321381-g1-tay-rua-bon-cau-và-nhà-tam-3-trong-1-duck-dang-chai-700ml-(hong)-og.jpg","attributes":null},{"name":"Xúc xích bò Vissan gói 160g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10007391G1","barcode":"8934572194343","cost":"13600","price":"17000","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-333","expiry":"2027-02-28","brand":"VISSAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/xuc-xich-bo-vissan-goi-160g_e3386f66-58ad-4ab1-b00d-73bb0cd81548-og.jpg","attributes":null},{"name":"Xúc xích lắc phô mai bắp bơ Heo Cao Bồi 64g","category":"Thực Phẩm Chế Biến","unit":"Ly","sku":"10321745LY","barcode":"8936034870093","cost":"7300","price":"9100","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-334","expiry":"2027-06-30","brand":"HEO CAO BỒI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/heo-cowboy-1--20230816074340.jpeg","attributes":null},{"name":"Bánh phồng tôm rau củ Sa Giang 100g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10141997G1","barcode":"8934746055753","cost":"8700","price":"10900","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-335","expiry":"2027-02-28","brand":"SA GIANG","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/sa-giang-banh-phong-tom-rau-cu-100g-20230727064500.jpg","attributes":null},{"name":"Bánh ngon Nue vị sữa tươi 33g","category":"Thực Phẩm Chế Biến","unit":"Cái","sku":"10183498CAI","barcode":"8936210940596","cost":"5600","price":"7000","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-336","expiry":"2027-02-28","brand":"","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/nue-banh-ngon-vi-sua-tuoi-33g-20230727064756.jpg","attributes":null},{"name":"Bánh bao Phú Mỹ Bakery thập cẩm trứng cút 280g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10170384G1","barcode":"8936024680459","cost":"26400","price":"33000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-337","expiry":"2027-04-30","brand":"PHÚ MỸ BAKERY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-bao-phu-my-bakery-thap-cam-trung-cut-280g-20221014063333-og.jpg","attributes":null},{"name":"Xúc xích Vườn Bia Đức Việt gói 500g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005516G1","barcode":"8935101600625","cost":"90100","price":"112600","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-338","expiry":"2027-04-30","brand":"ĐỨC VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/xuc-xich-vuon-bia-duc-viet-goi-500g_8e31fe08-bd2d-4487-8ec7-25dc35e43702-og.jpg","attributes":null},{"name":"Bánh mì tươi Kinh Đô xốt Pizza XX phô mai 70g","category":"Thực Phẩm Chế Biến","unit":"Cái","sku":"10140547CAI","barcode":"8934680045896","cost":"10400","price":"13000","tax":"8","opening":"20","minimum":"10","lot":"LOT-DL-339","expiry":"2027-04-30","brand":"KINH ĐÔ","image":"https://s3-hcmc02.higiocloud.vn/images/2023/02/banh-mi-tuoi-kinh-do-xot-pizza-xx-pho-mai-70g.jpg","attributes":null},{"name":"Bánh bao kim sa Kitkool 240g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10183843G1","barcode":"8936114061229","cost":"34300","price":"42900","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-340","expiry":"2027-02-28","brand":"KITKOOL","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/kitkool-banh-bao-kim-sa-240g-20230727064509.jpg","attributes":null},{"name":"Xúc xích Roma Đức Việt gói 500g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005307G1","barcode":"8935101605118","cost":"46400","price":"58000","tax":"8","opening":"45","minimum":"10","lot":"LOT-DL-341","expiry":"2027-06-30","brand":"ĐỨC VIỆT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/duc-viet-xuc-xich-roma-goi-500g_f8bd911a-53b4-496e-8dd7-828b1c3b6119-og.jpg","attributes":null},{"name":"Bánh bông nhài Bảo Minh gói 180g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005016G1","barcode":"8936017562786","cost":"29500","price":"36900","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-342","expiry":"2027-06-30","brand":"BẢO MINH","image":"https://s3-hcmc02.higiocloud.vn/images/2022/4ec8a07a-5658-4e6f-8220-dca1a398d281_20210908023355-og.jpg","attributes":null},{"name":"Bánh tráng sốt tôm Vị gói 125g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10241258G1","barcode":"8938530880040","cost":"27400","price":"34300","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-343","expiry":"2027-02-28","brand":"VỊ 2G","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427285841710241258-g1-dau-hu-trung-vi-nguyan--gui-220g-og.jpg","attributes":null},{"name":"Kim chi cải thảo cắt lát Ông Kim's túi 100g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005201G1","barcode":"8938500649356","cost":"12500","price":"15600","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-344","expiry":"2027-06-30","brand":"BIBIGO","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/10005201-20230829094559.jpeg","attributes":null},{"name":"Xúc xích Ông già Ika Klobasa mini  gói 250g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10005505G1","barcode":"8938500490279","cost":"63600","price":"79500","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-345","expiry":"2027-02-28","brand":"ÔNG GIÀ IKA","image":"https://s3-hcmc02.higiocloud.vn/images/2022/xuc-xich-ong-gia-ika-klobasa-mini-goi-250g.jpg","attributes":null},{"name":"Nem Bùi ABC Kinh bắc 170g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10184008G1","barcode":"8938521993056","cost":"28000","price":"35000","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-346","expiry":"2027-04-30","brand":"ABC","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/nem-bui-kinh-bac-170g-abc-20220411-20230822031652.jpg","attributes":null},{"name":"Bánh bao chay trắng Malai  40 chiếc 600g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10007204G1","barcode":"8935028300967","cost":"30900","price":"38600","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-347","expiry":"2027-04-30","brand":"MALAI","image":"https://s3-hcmc02.higiocloud.vn/images/2022/10007204-malai-banh-bao-chay-trang-40-chiec-600gr.jpg","attributes":null},{"name":"Trà sữa Go Thái Sơn 330ml","category":"Thực Phẩm Chế Biến","unit":"Chai","sku":"10240055CHA","barcode":"8936139140084","cost":"15600","price":"19500","tax":"8","opening":"35","minimum":"10","lot":"LOT-DL-348","expiry":"2027-02-28","brand":"THÁI SƠN","image":"https://s3-hcmc02.higiocloud.vn/images/2023/08/162427298711710240055-cha-tra-sua-vi-dou-toy-phyc-thinh-food-chai-20230817072042.jpg","attributes":null},{"name":"Long nhi Chả cốm ngon 300g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10183389G1","barcode":"8938520580356","cost":"47200","price":"59000","tax":"8","opening":"25","minimum":"10","lot":"LOT-DL-349","expiry":"2027-02-28","brand":"NOBRAND","image":"","attributes":null},{"name":"Bánh bao chay sữa dừa Phú Mỹ Bakery 200g","category":"Thực Phẩm Chế Biến","unit":"Gói","sku":"10007187G1","barcode":"8936024680152","cost":"16000","price":"20000","tax":"8","opening":"60","minimum":"10","lot":"LOT-DL-350","expiry":"2027-06-30","brand":"PHÚ MỸ BAKERY","image":"https://s3-hcmc02.higiocloud.vn/images/2022/banh-bao-chay-sua-dua-phu-my-bakery-200g-20221014063358-og.jpg","attributes":null},{"name":"Bàn chải cho bé 1 - 5 tuổi Lipzo Kids 1 lông mềm (giao màu ngẫu nhiên)","category":"Chăm Sóc Bé","unit":"Cái","sku":"10018681CAI","barcode":"8938500579080","cost":"36000","price":"45000","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-351","expiry":"2028-06-30","brand":"LIPZO","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ban-chai-cho-be-1-5-tuoi-lipzo-kids-1-long-mem-giao-mau-ngau-nhien-_3338cc00-cbb6-4298-b04e-417fd8678ec1-og.jpg","attributes":null},{"name":"Sữa tắm gội toàn thân không cay mắt Johnson's Baby 500ml","category":"Chăm Sóc Bé","unit":"Chai","sku":"10017376CHA","barcode":"9556006012413","cost":"148000","price":"185000","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-352","expiry":"2029-05-31","brand":"JOHNSON'S","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sua-tam-goi-toan-than-khong-cay-mat-johnson-s-baby-500ml_02059460-208b-459b-8d23-4c06d034e109-og.jpg","attributes":null},{"name":"Sữa tắm gội trẻ em Lactacyd Milky chai 500ml","category":"Chăm Sóc Bé","unit":"Chai","sku":"10311520CHA","barcode":"8936123410162","cost":"135900","price":"169900","tax":"8","opening":"60","minimum":"10","lot":"LOT-HP-353","expiry":"2028-06-30","brand":"LACTACYD","image":"https://s3-hcmc02.higiocloud.vn/images/2022/17410427912222-og.jpg","attributes":null},{"name":"Sữa tắm chứa sữa & yến mạch Johnson chai 500ml","category":"Chăm Sóc Bé","unit":"Chai","sku":"10162329CHA","barcode":"4801010534044","cost":"156800","price":"196000","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-354","expiry":"2029-05-31","brand":"JOHNSON'S","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/s-l1600-20230718042732.png","attributes":null},{"name":"Sữa tắm gội toàn thân Carrie Junior hương chery chai 700g","category":"Chăm Sóc Bé","unit":"Chai","sku":"10318801CHA","barcode":"8888202055040","cost":"160800","price":"201000","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-355","expiry":"2028-06-30","brand":"CARRIE JUNIOR","image":"https://s3-hcmc02.higiocloud.vn/images/2023/11/10318801-carrie-junior-tam-goi-huong-chery-700g-20231101025906.jpg","attributes":null},{"name":"Kem đánh răng trẻ em Aquafresh big teeth 6+","category":"Chăm Sóc Bé","unit":"Tuýp","sku":"10018367TUY","barcode":"5000347026720","cost":"33200","price":"41500","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-356","expiry":"2028-12-31","brand":"AQUAFRESH","image":"https://s3-hcmc02.higiocloud.vn/images/2023/11/10018367-20231124035410.jpg","attributes":null},{"name":"Miếng lót sơ sinh Bobby fresh newborn 1 - 64 miếng","category":"Chăm Sóc Bé","unit":"Gói","sku":"10615872G1","barcode":"8934755030758","cost":"82400","price":"103000","tax":"8","opening":"40","minimum":"10","lot":"LOT-HP-357","expiry":"2028-12-31","brand":"BOBBY","image":"","attributes":null},{"name":"Sữa nước Abbott Pediasure BA 3+ hương vani 237ml","category":"Chăm Sóc Bé","unit":"Chai","sku":"10317251CHA","barcode":"070074117454","cost":"37800","price":"47300","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-358","expiry":"2028-12-31","brand":"PEDIASURE","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10317251-20241105065227.jpg","attributes":null},{"name":"Dép lê Xuyên Á H21 108 size 36","category":"Chăm Sóc Bé","unit":"Đôi","sku":"10263668ZD","barcode":"8936073782340","cost":"55200","price":"69000","tax":"8","opening":"30","minimum":"10","lot":"LOT-HP-359","expiry":"2029-05-31","brand":"XUYÊN Á","image":"https://s3-hcmc02.higiocloud.vn/images/2022/dep-le-xuyen-a.png","attributes":null},{"name":"Sữa bột Nutifood GrowPlus trên 1 tuổi lon 850g","category":"Chăm Sóc Bé","unit":"Lon","sku":"10141839LON","barcode":"7350107131606","cost":"506000","price":"632500","tax":"8","opening":"30","minimum":"10","lot":"LOT-HP-360","expiry":"2029-05-31","brand":"NUTIFOOD","image":"","attributes":null},{"name":"Lốc 4 hộp sữa dinh dưỡng Similac Eye-Q hương vani 180ml","category":"Chăm Sóc Bé","unit":"Gói 4","sku":"10600867G4","barcode":"5099864010015","cost":"76000","price":"95000","tax":"8","opening":"50","minimum":"10","lot":"LOT-HP-361","expiry":"2028-06-30","brand":"SIMILAC","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/10600867-20241105064735.jpg","attributes":null},{"name":"Bộ 2 bàn chải đánh răng P/S lông tơ mềm mại","category":"Chăm Sóc Bé","unit":"Bộ","sku":"10406482ZBO","barcode":"8934839123475","cost":"27600","price":"34500","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-362","expiry":"2028-06-30","brand":"P/S","image":"https://s3-hcmc02.higiocloud.vn/images/2024/11/8934839127930_1-20241113061522.jpg","attributes":null},{"name":"Kem đánh răng Oral Clean Tom&Jerry Tutti Frutti 75ml","category":"Chăm Sóc Bé","unit":"Hộp","sku":"10628014HOP","barcode":"3800013510810","cost":"36900","price":"46100","tax":"8","opening":"25","minimum":"10","lot":"LOT-HP-363","expiry":"2029-05-31","brand":"ORAL CLEAN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/oral-clean-kdr-tre-em-tutti-frutti_c3e04abc-7dce-43e3-82ac-9dde52be62f6-og.jpg","attributes":null},{"name":"Kem đánh răng trẻ em P/S hương cam 2-6 tuổi 45g","category":"Chăm Sóc Bé","unit":"Hộp","sku":"10601183HOP","barcode":"8934839124434","cost":"15800","price":"19700","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-364","expiry":"2029-05-31","brand":"P/S","image":"https://s3-hcmc02.higiocloud.vn/images/2023/04/8934839128999_1-20230426063133.png","attributes":null},{"name":"Nước biển sâu trẻ em  Xisat 75ml","category":"Chăm Sóc Bé","unit":"Hộp","sku":"10266269HOP","barcode":"8936034560505","cost":"32000","price":"40000","tax":"8","opening":"20","minimum":"10","lot":"LOT-HP-365","expiry":"2028-12-31","brand":"XISAT","image":"https://s3-hcmc02.higiocloud.vn/images/2023/07/xisat-nuoc-bien-sau-tre-em-75ml-20230727063859.jpg","attributes":null},{"name":"Khăn tay WinMart Home cotton 30x40x42g","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10264882CAI","barcode":"8934954012456","cost":"20000","price":"25000","tax":"8","opening":"30","minimum":"8","lot":"LOT-GD-366","expiry":"","brand":"WMHOME","image":"https://s3-hcmc02.higiocloud.vn/images/2022/khan-tay-winmart-home-cotton-30x40x42g.png","attributes":null},{"name":"Cốc nước Inochi Nagoya 350ml thấp","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10250340CAI","barcode":"8935275214147","cost":"20800","price":"26000","tax":"8","opening":"30","minimum":"8","lot":"LOT-GD-367","expiry":"","brand":"INOCHI","image":"https://s3-hcmc02.higiocloud.vn/images/2024/01/image-20240116023036.jpg","attributes":null},{"name":"Kéo rồng Cán vàng Hùng Phát Phát","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10025986CAI","barcode":"8936054488247","cost":"84000","price":"105000","tax":"8","opening":"30","minimum":"8","lot":"LOT-GD-368","expiry":"","brand":"HÙNG PHÁT PHÁT","image":"https://s3-hcmc02.higiocloud.vn/images/2022/9530859913246-og.jpg","attributes":null},{"name":"Bàn chải nhà tắm Aisen TH004","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10026486CAI","barcode":"4901105446082","cost":"78400","price":"98000","tax":"8","opening":"40","minimum":"8","lot":"LOT-GD-369","expiry":"","brand":"AISEN","image":"https://s3-hcmc02.higiocloud.vn/images/2022/ban-chai-nha-tam-aisen-th004-20221007080914-og.jpg","attributes":null},{"name":"Bát giấy WinMart Home 18oz 540ml (10c/g)","category":"Đồ Dùng Gia Đình","unit":"Gói","sku":"10167099G1","barcode":"8934954014795","cost":"20800","price":"26000","tax":"8","opening":"30","minimum":"8","lot":"LOT-GD-370","expiry":"","brand":"WMHOME","image":"https://s3-hcmc02.higiocloud.vn/images/2024/10/frame-2-3--20241029081618.jpg","attributes":null},{"name":"Gói 2 miếng cước inox chà nồi Scotch Brite 30g","category":"Đồ Dùng Gia Đình","unit":"Gói","sku":"10027131G1","barcode":"8935107563795","cost":"34600","price":"43200","tax":"8","opening":"30","minimum":"8","lot":"LOT-GD-371","expiry":"","brand":"SCOTCH-BRITE","image":"https://s3-hcmc02.higiocloud.vn/images/2023/02/mieng-co-rua-inox-scotch-brite-30g.jpg","attributes":null},{"name":"Sáp thơm Glade hương oải hương 180g","category":"Đồ Dùng Gia Đình","unit":"Hộp","sku":"10019727HOP","barcode":"66626481","cost":"46400","price":"58000","tax":"8","opening":"25","minimum":"8","lot":"LOT-GD-372","expiry":"","brand":"GLADE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sap-thom-glade-huong-hoa-lavender-180gr-1.jpg","attributes":null},{"name":"Bộ chổi và ky bầu Cleaning","category":"Đồ Dùng Gia Đình","unit":"Bộ","sku":"10250265ZBO","barcode":"8935275208139","cost":"85600","price":"107000","tax":"8","opening":"20","minimum":"8","lot":"LOT-GD-373","expiry":"","brand":"CLEANING","image":"https://s3-hcmc02.higiocloud.vn/images/2022/bo-choi-va-ky-bau-cleaning-20221007080735-og.jpg","attributes":null},{"name":"Chảo cạn inox 5 đáy Sunhouse IN26M4","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10250984CAI","barcode":"8935259815025","cost":"479200","price":"599000","tax":"8","opening":"40","minimum":"8","lot":"LOT-GD-374","expiry":"","brand":"SUNHOUSE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sunhouse-chao-can-inox-5-day-in26m4_19f88692-eda4-4475-9c37-8f21206cbedf-og.jpg","attributes":null},{"name":"Khăn rửa mặt sợi tre UNOBABY 28 x 50cm","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10306387CAI","barcode":"8936104720044","cost":"36800","price":"46000","tax":"8","opening":"15","minimum":"8","lot":"LOT-GD-375","expiry":"","brand":"S'BABY","image":"https://s3-hcmc02.higiocloud.vn/images/2023/09/10306387-min-20230915065920.png","attributes":null},{"name":"Thùng gạo Sendai  Inochi 12kg","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10250264CAI","barcode":"8935275211030","cost":"148800","price":"186000","tax":"8","opening":"25","minimum":"8","lot":"LOT-GD-376","expiry":"","brand":"INOCHI","image":"https://s3-hcmc02.higiocloud.vn/images/2023/02/thung-gao-sendai-inochi-12kg.jpg","attributes":null},{"name":"Bộ lau nhà  SunHouse 360 KS-CL330S","category":"Đồ Dùng Gia Đình","unit":"Bộ","sku":"10250938ZBO","barcode":"8935259812178","cost":"375200","price":"469000","tax":"8","opening":"30","minimum":"8","lot":"LOT-GD-377","expiry":"","brand":"SUNHOUSE","image":"https://s3-hcmc02.higiocloud.vn/images/2022/sunhouse-bo-lau-nha-360-ks-cl330s_28f2c575-074d-4573-9074-8217b3469946-og.jpg","attributes":null},{"name":"Nồi Lock&Lock Stone 2 tay cầm LCA6242D 24cm (Dùng bếp từ)","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10025835CAI","barcode":"6944662534944","cost":"393600","price":"492000","tax":"8","opening":"15","minimum":"8","lot":"LOT-GD-378","expiry":"","brand":"LOCK&LOCK","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162428254899210025835-cai-lo-he-og.jpg","attributes":null},{"name":"Khăn lau siêu mềm Viethop-VN02 30x30cm","category":"Đồ Dùng Gia Đình","unit":"Cái","sku":"10232170CAI","barcode":"8938511172829","cost":"15200","price":"19000","tax":"8","opening":"25","minimum":"8","lot":"LOT-GD-379","expiry":"","brand":"VẠN NĂNG","image":"https://s3-hcmc02.higiocloud.vn/images/2022/162427283341810232170-cai-bo-5-dao-làm-bep-eco-imat-kn-5ps-og.jpg","attributes":null},{"name":"Màng bọc thực phẩm PVC 30CMX150M Dao nhựa Winmart Home","category":"Đồ Dùng Gia Đình","unit":"Hộp","sku":"10166023HOP","barcode":"8934954013965","cost":"87200","price":"109000","tax":"8","opening":"40","minimum":"8","lot":"LOT-GD-380","expiry":"","brand":"WMHOME","image":"https://s3-hcmc02.higiocloud.vn/images/2022/8934954013965.jpg","attributes":null}]
    $products$::jsonb;
    IF jsonb_array_length(v_json) <> 380 THEN
        RAISE EXCEPTION 'Embedded catalog must contain exactly 380 rows; found %', jsonb_array_length(v_json);
    END IF;
    -- Category names in the workbook are leaf categories. Insert each distinct category once.
    FOR v_category_row IN SELECT DISTINCT value->>'category' AS category FROM jsonb_array_elements(v_json) ORDER BY 1 LOOP
        v_category := md5('seed-category:'||v_store::text||':'||v_category_row.category)::uuid;
        IF NOT EXISTS (SELECT 1 FROM categories WHERE store_id=v_store AND name=v_category_row.category) THEN
            INSERT INTO categories(id,store_id,parent_id,name,display_order,image_url,is_visible,created_at)
            VALUES(v_category,v_store,NULL,v_category_row.category,0,NULL,TRUE,'2026-08-20+07')
            ON CONFLICT (id) DO NOTHING;
        END IF;
    END LOOP;
    FOR v_product_row IN SELECT value FROM jsonb_array_elements(v_json) LOOP
        -- Preserve pre-existing catalog rows by SKU code. Missing source rows are reconstructed.
        IF NOT EXISTS (SELECT 1 FROM skus WHERE store_id=v_store AND sku_code=v_product_row.value->>'sku') THEN
            v_category := md5('seed-category:'||v_store::text||':'||(v_product_row.value->>'category'))::uuid;
            v_sku := md5('seed-sku:'||v_store::text||':'||(v_product_row.value->>'sku'))::uuid;
            INSERT INTO products(id,store_id,category_id,name,description,brand,base_unit,image_url,status,created_at,updated_at)
            SELECT md5('seed-product:'||v_store::text||':'||(v_product_row.value->>'sku'))::uuid,v_store,
                   c.id,v_product_row.value->>'name',NULL,NULLIF(v_product_row.value->>'brand',''),
                   v_product_row.value->>'unit',NULLIF(v_product_row.value->>'image',''),'Active','2026-08-20+07','2026-08-20+07'
            FROM categories c WHERE c.store_id=v_store AND c.name=v_product_row.value->>'category'
            ON CONFLICT (id) DO NOTHING;
            INSERT INTO skus(id,product_id,store_id,sku_code,barcode,attributes,cost_price,sell_price,tax_rate,is_active,created_at,updated_at)
            VALUES(v_sku,md5('seed-product:'||v_store::text||':'||(v_product_row.value->>'sku'))::uuid,v_store,
                   v_product_row.value->>'sku',v_product_row.value->>'barcode',NULLIF(v_product_row.value->'attributes','null'::jsonb),
                   (v_product_row.value->>'cost')::numeric,(v_product_row.value->>'price')::numeric,(v_product_row.value->>'tax')::numeric,TRUE,
                   '2026-08-20+07','2026-08-20+07')
            ON CONFLICT (store_id,sku_code) DO NOTHING;
        END IF;
    END LOOP;
    SELECT count(*) INTO v_product_count FROM skus WHERE store_id=v_store;
    IF v_product_count < 380 THEN
        RAISE EXCEPTION 'Store % has only % SKUs after catalog import; expected all 380 source products',v_store,v_product_count;
    END IF;
    IF EXISTS (SELECT 1 FROM jsonb_array_elements(v_json) x
               WHERE NOT EXISTS (SELECT 1 FROM skus s WHERE s.store_id=v_store AND s.sku_code=x.value->>'sku')) THEN
        RAISE EXCEPTION 'At least one of the 380 embedded source SKUs is missing after import';
    END IF;

    -- Grant the complete permission catalog installed by this file;
    -- restore the standard role grants idempotently so the relation table is fully represented.
    INSERT INTO role_permissions(id,role_id,permission_id,granted_by,granted_at)
    SELECT md5('seed-role-permission:'||r.id::text||':'||p.id::text)::uuid,r.id,p.id,v_owner,'2026-08-20+07'
    FROM roles r CROSS JOIN permissions p
    WHERE r.store_id IS NULL AND r.name='Owner'
    ON CONFLICT (role_id,permission_id) DO NOTHING;
    INSERT INTO role_permissions(id,role_id,permission_id,granted_by,granted_at)
    SELECT md5('seed-role-permission:'||r.id::text||':'||p.id::text)::uuid,r.id,p.id,v_owner,'2026-08-20+07'
    FROM roles r CROSS JOIN permissions p
    WHERE r.store_id IS NULL AND r.name='StoreManager'
      AND p.code NOT IN ('stores:manage','roles:manage','member_tiers:manage','reports:profit_view','config:manage_global','audit_logs:read')
    ON CONFLICT (role_id,permission_id) DO NOTHING;
    INSERT INTO role_permissions(id,role_id,permission_id,granted_by,granted_at)
    SELECT md5('seed-role-permission:'||r.id::text||':'||p.id::text)::uuid,r.id,p.id,v_owner,'2026-08-20+07'
    FROM roles r CROSS JOIN permissions p
    WHERE r.store_id IS NULL AND r.name='Cashier'
      AND p.code IN ('stores:read','categories:read','products:read','skus:read','inventory:read','shifts:manage_own',
        'orders:create_own','orders:read_own','orders:cancel_own','payments:create_own','payments:read','invoices:read',
        'customers:read','customers:create','customers:manage','member_tiers:read','promotions:read','vouchers:read','vouchers:apply_own','config:read','store_layouts:read','product_placements:read','picking_orders:read')
    ON CONFLICT (role_id,permission_id) DO NOTHING;

    -- Default units for case/bundle SKUs and customer-group price examples.
    INSERT INTO unit_conversions(id,sku_id,unit_name,conversion_factor,sell_price)
    SELECT md5('seed-conversion:'||s.id::text)::uuid,s.id,'Thùng',12,s.sell_price*12
    FROM skus s JOIN products p ON p.id=s.product_id
    WHERE s.store_id=v_store AND p.base_unit IN ('Chai','Lon','Hộp','Gói')
      AND s.sku_code IN (SELECT value->>'sku' FROM jsonb_array_elements(v_json) WITH ORDINALITY WHERE ordinality % 17=0)
    ON CONFLICT (sku_id,unit_name) DO NOTHING;
    INSERT INTO price_lists(id,store_id,sku_id,price,valid_from,valid_to,customer_group,created_by,created_at)
    SELECT md5('seed-pricelist:'||s.id::text)::uuid,v_store,s.id,round(s.sell_price*0.97,2),
           '2026-11-01+07','2026-11-30 23:59:59+07','Silver',v_manager,'2026-10-28+07'
    FROM skus s WHERE s.store_id=v_store AND s.sku_code IN
      (SELECT value->>'sku' FROM jsonb_array_elements(v_json) WITH ORDINALITY WHERE ordinality % 41=0)
    ON CONFLICT (id) DO NOTHING;

    RAISE NOTICE 'Demo catalog ready: 380 SKUs. Preparing historical shifts and inventory.';
    ANALYZE products; ANALYZE skus; ANALYZE categories;
    -- POS shifts, realistic open/close float, assigned by cashier and register.
    FOR v_day IN SELECT d::date FROM generate_series('2026-09-01'::date,'2026-12-31'::date,'1 day') d LOOP
        IF extract(dow FROM v_day) NOT IN (0) THEN
            FOR v_i IN 1..2 LOOP
                v_shift_store := v_store;
                v_shift_by_day := CASE WHEN v_i=1 THEN v_cashier ELSE v_manager END;
                SELECT id INTO v_register FROM pos_registers
                WHERE store_id=v_store AND code=CASE WHEN v_i=1 THEN 'POS-01' ELSE 'POS-02' END;
                IF v_register IS NULL THEN
                    RAISE EXCEPTION 'Missing POS register % for store %',CASE WHEN v_i=1 THEN 'POS-01' ELSE 'POS-02' END,v_store;
                END IF;
                v_shift := md5('seed-shift:'||v_day::text||':'||v_i::text)::uuid;
                INSERT INTO shifts(id,store_id,register_id,employee_id,opening_cash,closing_cash,actual_cash,status,note,opened_at,closed_at)
                VALUES(v_shift,v_shift_store,v_register,v_shift_by_day,1000000,
                       1000000+((extract(doy from v_day)::int*17321+v_i*9073)%1800000),
                       1000000+((extract(doy from v_day)::int*17321+v_i*9073)%1800000)+((extract(doy from v_day)::int%5)-2)*10000,
                       'Closed',CASE WHEN extract(dow from v_day)=6 THEN 'Ca cuối tuần' ELSE 'Đối soát cuối ca' END,
                       (v_day+time '07:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
                       (v_day+time '15:00') AT TIME ZONE 'Asia/Ho_Chi_Minh')
                ON CONFLICT (id) DO NOTHING;
            END LOOP;
        END IF;
    END LOOP;

    -- Monthly promotions and matching vouchers.
    FOR v_month IN 9..12 LOOP
        v_promotion := md5('seed-promotion:2026:'||v_month::text)::uuid;
        INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
        VALUES(v_promotion,v_store,
               CASE v_month WHEN 9 THEN 'Tựu trường - ưu đãi đồ uống' WHEN 10 THEN 'Tháng 10 - chăm sóc gia đình' WHEN 11 THEN 'Ngày hội thành viên' ELSE 'Lễ hội cuối năm' END,
               'CartPercent',5,150000,30000,NULL,50,FALSE,FALSE,'All','Active',
               make_timestamptz(2026,v_month,1,0,0,0,'Asia/Ho_Chi_Minh'),
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh',v_manager,
               make_timestamptz(2026,v_month,1,8,0,0,'Asia/Ho_Chi_Minh'))
        ON CONFLICT (id) DO NOTHING;
        v_voucher := md5('seed-voucher:2026:'||v_month::text)::uuid;
        INSERT INTO vouchers(id,promotion_id,code,max_uses,used_count,per_customer_limit,is_active,expires_at)
        VALUES(v_voucher,v_promotion,'THANG'||v_month||'2026',1000,0,2,TRUE,
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh')
        ON CONFLICT (code) DO NOTHING;
        INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
        VALUES(md5('seed-product-promotion:2026:'||v_month::text)::uuid,v_store,
               'Ưu đãi nhóm hàng tháng '||v_month,'PercentSku',5,0,30000,NULL,20,TRUE,FALSE,'Category','Active',
               make_timestamptz(2026,v_month,1,0,0,0,'Asia/Ho_Chi_Minh'),
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh',
               v_manager,make_timestamptz(2026,v_month,1,8,0,0,'Asia/Ho_Chi_Minh'))
        ON CONFLICT (id) DO NOTHING;
    END LOOP;

    -- Category-targeted campaigns create explicit target relations.
    INSERT INTO promotion_targets(id,promotion_id,category_id,sku_id)
    SELECT md5('seed-promotion-target:'||pr.id::text||':'||c.id::text)::uuid,pr.id,c.id,NULL
    FROM promotions pr JOIN categories c ON c.store_id=pr.store_id
    WHERE pr.id IN (SELECT md5('seed-product-promotion:2026:'||m::text)::uuid FROM generate_series(9,12) m)
      AND c.id=(SELECT c2.id FROM categories c2 WHERE c2.store_id=pr.store_id ORDER BY c2.id LIMIT 1)
    ON CONFLICT (id) DO NOTHING;

    -- Stock receipt cycle: every 2 weeks; 12-18 distinct SKUs per voucher.
    INSERT INTO stock_entries(id,store_id,sku_id,qty_on_hand,min_stock,average_cost,last_updated)
    SELECT md5('seed-stock-entry:'||v_store::text||':'||s.id::text)::uuid,v_store,s.id,
           COALESCE((x.value->>'opening')::numeric,24),COALESCE((x.value->>'minimum')::numeric,5),s.cost_price,'2026-09-01+07'
    FROM skus s JOIN jsonb_array_elements(v_json) x(value) ON x.value->>'sku'=s.sku_code
    WHERE s.store_id=v_store
    ON CONFLICT (store_id,sku_id) DO NOTHING;
    INSERT INTO stock_batches(id,store_id,sku_id,batch_no,qty,expiry_date,received_at)
    SELECT md5('seed-stock-batch:'||v_store::text||':'||s.id::text)::uuid,v_store,s.id,
           COALESCE(NULLIF(x.value->>'lot',''), 'OPEN-'||s.sku_code),COALESCE((x.value->>'opening')::numeric,24),
           NULLIF(x.value->>'expiry','')::date,'2026-09-01+07'
    FROM skus s JOIN jsonb_array_elements(v_json) x(value) ON x.value->>'sku'=s.sku_code
    WHERE s.store_id=v_store
    ON CONFLICT (store_id,sku_id,batch_no) DO NOTHING;
    INSERT INTO stock_transactions(id,store_id,sku_id,type,qty,unit_cost,order_id,stock_in_voucher_id,note,created_by,created_at)
    SELECT md5('seed-initial-stock:'||s.id::text)::uuid,v_store,s.id,'StockIn',(x.value->>'opening')::numeric,
           s.cost_price,NULL,NULL,'Seed opening balance from 380-product source workbook',v_manager,'2026-09-01+07'
    FROM skus s JOIN jsonb_array_elements(v_json) x(value) ON x.value->>'sku'=s.sku_code
    WHERE s.store_id=v_store AND (x.value->>'opening')::numeric>0
    ON CONFLICT (id) DO NOTHING;

    FOR v_i IN 0..8 LOOP
        v_day := date '2026-09-01' + v_i*14;
        v_order := md5('seed-stock-voucher:'||v_i::text)::uuid;
        INSERT INTO stock_in_vouchers(id,store_id,supplier_id,total_amount,status,note,created_by,created_at)
        VALUES(v_order,v_store,v_supplier,0,'Completed','Nhập hàng định kỳ - tuần '||to_char(v_day,'IW'),v_manager,(v_day+time '06:30') AT TIME ZONE 'Asia/Ho_Chi_Minh')
        ON CONFLICT (id) DO NOTHING;
        FOR v_product_row IN SELECT s.id sku_id,s.cost_price,COALESCE((x.value->>'opening')::numeric,24) opening,s.sku_code
                 FROM skus s JOIN jsonb_array_elements(v_json) WITH ORDINALITY x(value,ord)
                   ON x.value->>'sku'=s.sku_code
                 WHERE s.store_id=v_store AND (x.ord+v_i)%23=0 LIMIT 18 LOOP
            v_qty := 12 + ((v_i*7+length(v_product_row.sku_code))%25);
            INSERT INTO stock_in_voucher_items(id,voucher_id,sku_id,qty,unit_price,total_price,batch_no,expiry_date)
            VALUES(md5('seed-stock-voucher-item:'||v_i::text||':'||v_product_row.sku_id::text)::uuid,v_order,v_product_row.sku_id,v_qty,v_product_row.cost_price,v_qty*v_product_row.cost_price,
                   'RCV-'||to_char(v_day,'YYMMDD')||'-'||right(v_product_row.sku_code,8),NULL)
            ON CONFLICT (id) DO NOTHING;
            INSERT INTO stock_batches(id,store_id,sku_id,batch_no,qty,expiry_date,received_at)
            VALUES(md5('seed-receipt-batch:'||v_i::text||':'||v_product_row.sku_id::text)::uuid,v_store,v_product_row.sku_id,
                   'RCV-'||to_char(v_day,'YYMMDD')||'-'||right(v_product_row.sku_code,8),v_qty,NULL,(v_day+time '06:30') AT TIME ZONE 'Asia/Ho_Chi_Minh')
            ON CONFLICT (store_id,sku_id,batch_no) DO NOTHING;
            INSERT INTO stock_transactions(id,store_id,sku_id,type,qty,unit_cost,order_id,stock_in_voucher_id,note,created_by,created_at)
            VALUES(md5('seed-stock-in-tx:'||v_i::text||':'||v_product_row.sku_id::text)::uuid,v_store,v_product_row.sku_id,'StockIn',v_qty,v_product_row.cost_price,NULL,v_order,'Seed receipt against completed stock-in voucher',v_manager,(v_day+time '06:45') AT TIME ZONE 'Asia/Ho_Chi_Minh')
            ON CONFLICT (id) DO NOTHING;
            UPDATE stock_entries SET
                average_cost=CASE WHEN qty_on_hand+v_qty>0 THEN round((qty_on_hand*average_cost+v_qty*v_product_row.cost_price)/(qty_on_hand+v_qty),2) ELSE v_product_row.cost_price END,
                qty_on_hand=qty_on_hand+v_qty,last_updated=(v_day+time '06:45') AT TIME ZONE 'Asia/Ho_Chi_Minh'
            WHERE store_id=v_store AND sku_id=v_product_row.sku_id;
        END LOOP;
        UPDATE stock_in_vouchers v SET total_amount=COALESCE((SELECT sum(total_price) FROM stock_in_voucher_items i WHERE i.voucher_id=v.id),0)
        WHERE v.id=v_order;
        IF v_i%2=0 THEN
            INSERT INTO supplier_payments(id,supplier_id,voucher_id,amount,method,paid_at,created_by,note)
            SELECT md5('seed-supplier-payment:'||v_i::text)::uuid,v_supplier,v_order,v.total_amount*0.6,
                   CASE WHEN v_i%4=0 THEN 'BankTransfer' ELSE 'Cash' END,
                   v.created_at+interval '2 days',v_manager,'Thanh toán một phần; phần còn lại theo kỳ hạn'
            FROM stock_in_vouchers v WHERE v.id=v_order AND v.total_amount>0
            ON CONFLICT (id) DO NOTHING;
        END IF;
    END LOOP;

    RAISE NOTICE 'Demo receipts/stock ready. Generating historical sales.';
    ANALYZE stock_entries; ANALYZE stock_batches; ANALYZE stock_transactions;
    ANALYZE stock_in_voucher_items; ANALYZE customers; ANALYZE shifts;
    -- Customer invoices, payments, sale-out ledger and points. 12 orders/day, 6 days/week.
    -- Item quantities are constrained to imported opening stock; use products with ample stock.
    FOR v_day IN SELECT d::date FROM generate_series('2026-09-01'::date,'2026-12-31'::date,'1 day') d LOOP
        IF extract(dow FROM v_day) <> 0 THEN
            v_month := extract(month from v_day)::int;
            FOR v_order_no IN 1..12 LOOP
                v_shift := md5('seed-shift:'||v_day::text||':'||CASE WHEN v_order_no%2=0 THEN '1' ELSE '2' END)::uuid;
                v_shift_by_day := CASE WHEN v_order_no%2=0 THEN v_cashier ELSE v_manager END;
                v_order := md5('seed-order:'||to_char(v_day,'YYYYMMDD')||':'||lpad(v_order_no::text,2,'0'))::uuid;
                IF EXISTS (SELECT 1 FROM orders WHERE id=v_order) THEN CONTINUE; END IF;
                v_customer := CASE v_order_no%5 WHEN 0 THEN NULL WHEN 1 THEN (SELECT id FROM customers WHERE phone='0908000001') WHEN 2 THEN (SELECT id FROM customers WHERE phone='0908000002') WHEN 3 THEN (SELECT id FROM customers WHERE phone='0908000003') ELSE (SELECT id FROM customers WHERE phone='0908000004') END;
                v_subtotal := 0; v_discount := 0; v_tax := 0;
                INSERT INTO orders(id,store_id,shift_id,customer_id,status,currency_code,subtotal,discount_total,tax_total,grand_total,note,applied_voucher_id,applied_voucher_code,created_by,created_at,paid_at,cancel_reason)
                VALUES(v_order,v_store,v_shift,v_customer,'Draft','VND',0,0,0,0,NULL,NULL,NULL,v_shift_by_day,
                       ((v_day+time '08:00') AT TIME ZONE 'Asia/Ho_Chi_Minh')+make_interval(mins=>v_order_no*31),NULL,NULL)
                ON CONFLICT (id) DO NOTHING;
                FOR v_j IN 1..(2+(v_order_no%3)) LOOP
                    v_qty := 1+((v_order_no+v_j+extract(doy from v_day)::int)%3);
                    SELECT s.id,s.sku_code,s.sell_price,s.tax_rate INTO v_sku,v_sku_code,v_price,v_tax
                    FROM skus s JOIN jsonb_array_elements(v_json) WITH ORDINALITY x(value,ord) ON x.value->>'sku'=s.sku_code
                    WHERE s.store_id=v_store AND s.is_active
                      AND EXISTS (SELECT 1 FROM stock_entries se WHERE se.store_id=v_store AND se.sku_id=s.id AND se.qty_on_hand>=v_qty)
                      AND NOT EXISTS (SELECT 1 FROM order_items oi WHERE oi.order_id=v_order AND oi.sku_id=s.id)
                    ORDER BY mod(x.ord-(((v_order_no*13+v_j*29+extract(doy from v_day)::int*7)%380)+1)+380,380)
                    LIMIT 1;
                    IF v_sku IS NULL THEN CONTINUE; END IF;
                    v_tax := round((v_price*v_qty)*(v_tax/100),2);
                    INSERT INTO order_items(id,order_id,sku_id,qty,unit_price,discount_amount,tax_amount,line_total)
                    VALUES(md5('seed-order-item:'||v_order::text||':'||v_j::text)::uuid,v_order,v_sku,v_qty,v_price,0,v_tax,v_price*v_qty+v_tax)
                    ON CONFLICT (id) DO NOTHING;
                    UPDATE stock_entries SET qty_on_hand=qty_on_hand-v_qty,
                        last_updated=((v_day+time '08:00') AT TIME ZONE 'Asia/Ho_Chi_Minh')+make_interval(mins=>v_order_no*31+4)
                    WHERE store_id=v_store AND sku_id=v_sku;
                    v_subtotal := v_subtotal+v_price*v_qty;
                END LOOP;
                IF v_subtotal=0 THEN CONTINUE; END IF;
                v_discount := CASE WHEN v_order_no%4=0 AND v_subtotal>=150000 THEN least(30000,round(v_subtotal*0.05,2)) ELSE 0 END;
                SELECT COALESCE(sum(tax_amount),0) INTO v_tax FROM order_items WHERE order_id=v_order;
                v_total := round(v_subtotal-v_discount+v_tax,2);
                v_paid_at := ((v_day+time '08:00') AT TIME ZONE 'Asia/Ho_Chi_Minh')+make_interval(mins=>v_order_no*31+4);
                v_voucher := CASE WHEN v_discount>0 THEN md5('seed-voucher:2026:'||v_month::text)::uuid ELSE NULL END;
                UPDATE orders SET status='Paid',subtotal=v_subtotal,discount_total=v_discount,tax_total=v_tax,grand_total=v_total,
                                  applied_voucher_id=v_voucher,applied_voucher_code=CASE WHEN v_voucher IS NULL THEN NULL ELSE 'THANG'||v_month||'2026' END,paid_at=v_paid_at
                WHERE id=v_order;
                IF v_discount>0 AND v_voucher IS NOT NULL THEN
                    INSERT INTO order_discounts(id,order_id,promotion_id,voucher_id,discount_amount,description,applied_at)
                    VALUES(md5('seed-order-discount:'||v_order::text)::uuid,v_order,md5('seed-promotion:2026:'||v_month::text)::uuid,v_voucher,v_discount,'Ưu đãi hóa đơn tháng '||v_month,v_paid_at)
                    ON CONFLICT (id) DO NOTHING;
                    INSERT INTO voucher_usages(id,voucher_id,customer_id,order_id,used_at)
                    SELECT md5('seed-voucher-use:'||v_order::text)::uuid,v_voucher,v_customer,v_order,v_paid_at
                    WHERE v_customer IS NOT NULL
                    ON CONFLICT (voucher_id,order_id) DO NOTHING;
                    UPDATE vouchers SET used_count=(SELECT count(*) FROM voucher_usages WHERE voucher_id=v_voucher) WHERE id=v_voucher;
                END IF;
                INSERT INTO payments(id,order_id,method,amount,change_amount,transaction_ref,merchant_reference,status,gateway_response_json,paid_at)
                VALUES(md5('seed-payment:'||v_order::text)::uuid,v_order,
                       CASE v_order_no%5 WHEN 0 THEN 'Card' WHEN 1 THEN 'BankTransfer' WHEN 2 THEN 'MoMo' ELSE 'Cash' END,
                       CASE WHEN v_order_no%5=3 THEN v_total+20000 ELSE v_total END,
                       CASE WHEN v_order_no%5=3 THEN 20000 ELSE NULL END,
                       CASE WHEN v_order_no%5 IN (0,1,2) THEN 'DEMO-'||to_char(v_day,'YYYYMMDD')||'-'||lpad(v_order_no::text,3,'0') ELSE NULL END,
                       CASE WHEN v_order_no%5 IN (1,2) THEN 'MREF'||to_char(v_day,'YYMMDD')||lpad(v_order_no::text,4,'0') ELSE NULL END,
                       'Success',CASE WHEN v_order_no%5 IN (1,2) THEN '{"seed":true,"gateway":"sandbox"}'::jsonb ELSE NULL END,v_paid_at)
                ON CONFLICT (id) DO NOTHING;
                INSERT INTO invoices(id,order_id,invoice_no,buyer_name,buyer_tax_code,buyer_address,total_before_tax,tax_amount,grand_total,issued_at)
                VALUES(md5('seed-invoice:'||v_order::text)::uuid,v_order,'HD-'||(SELECT code FROM stores WHERE id=v_store)||'-'||to_char(v_day,'YYYYMMDD')||'-'||lpad(v_order_no::text,6,'0'),
                       CASE WHEN v_customer IS NOT NULL THEN (SELECT name FROM customers WHERE id=v_customer) ELSE NULL END,NULL,NULL,
                       v_subtotal-v_discount,v_tax,v_total,v_paid_at)
                ON CONFLICT (order_id) DO NOTHING;
                INSERT INTO invoice_sequences(store_id,invoice_date,last_value)
                VALUES(v_store,v_day,v_order_no)
                ON CONFLICT (store_id,invoice_date) DO UPDATE SET last_value=GREATEST(invoice_sequences.last_value,EXCLUDED.last_value);
                INSERT INTO stock_transactions(id,store_id,sku_id,type,qty,unit_cost,order_id,stock_in_voucher_id,note,created_by,created_at)
                SELECT md5('seed-sale-tx:'||oi.id::text)::uuid,v_store,oi.sku_id,'SaleOut',oi.qty,s.cost_price,oi.order_id,NULL,'Seed POS sale transaction',v_shift_by_day,v_paid_at
                FROM order_items oi JOIN skus s ON s.id=oi.sku_id WHERE oi.order_id=v_order
                ON CONFLICT (id) DO NOTHING;
                IF v_customer IS NOT NULL THEN
                    UPDATE customers SET total_spending=total_spending+v_total,
                        member_tier_id=CASE WHEN total_spending+v_total>=30000000 THEN v_vip
                                            WHEN total_spending+v_total>=15000000 THEN v_gold
                                            WHEN total_spending+v_total>=5000000 THEN v_silver ELSE v_normal END
                    WHERE id=v_customer;
                    SELECT mt.point_rate INTO v_rate FROM customers c JOIN member_tiers mt ON mt.id=c.member_tier_id WHERE c.id=v_customer;
                    INSERT INTO point_transactions(id,customer_id,order_id,type,points,note,created_at)
                    VALUES(md5('seed-points:'||v_order::text)::uuid,v_customer,v_order,'Earn',round((v_total*COALESCE(v_rate,0.01))/1000.0,2),'Tích điểm theo hạng thành viên sau hóa đơn POS',v_paid_at)
                    ON CONFLICT (id) DO NOTHING;
                    UPDATE loyalty_accounts SET points_balance=COALESCE((SELECT sum(CASE WHEN type='Redeem' THEN -points ELSE points END) FROM point_transactions WHERE customer_id=v_customer),0),last_updated=v_paid_at
                    WHERE customer_id=v_customer;
                END IF;
                v_order_count := v_order_count+1;
            END LOOP;
        END IF;
    END LOOP;

    -- One split tender example: redeem 10 loyalty points (10,000 VND) and settle the balance in cash.
    v_order := md5('seed-order:20261219:04')::uuid;
    IF EXISTS (SELECT 1 FROM orders WHERE id=v_order)
       AND NOT EXISTS (SELECT 1 FROM payments WHERE id=md5('seed-split-points-payment:'||v_order::text)::uuid) THEN
        UPDATE payments SET amount=amount-10000
        WHERE id=md5('seed-payment:'||v_order::text)::uuid AND amount>10000;
        INSERT INTO payments(id,order_id,method,amount,change_amount,transaction_ref,merchant_reference,status,gateway_response_json,paid_at)
        SELECT md5('seed-split-points-payment:'||o.id::text)::uuid,o.id,'Points',10000,NULL,NULL,NULL,'Success',NULL,o.paid_at
        FROM orders o WHERE o.id=v_order AND o.grand_total>10000
        ON CONFLICT (id) DO NOTHING;
        INSERT INTO point_transactions(id,customer_id,order_id,type,points,note,created_at)
        SELECT md5('seed-split-points-ledger:'||o.id::text)::uuid,o.customer_id,o.id,'Redeem',10,
               'Đổi 10 điểm (10.000đ) khi thanh toán tách phương thức',o.paid_at
        FROM orders o WHERE o.id=v_order AND o.customer_id IS NOT NULL
        ON CONFLICT (id) DO NOTHING;
        UPDATE loyalty_accounts la SET points_balance=COALESCE((SELECT sum(CASE WHEN pt.type='Redeem' THEN -pt.points ELSE pt.points END)
                FROM point_transactions pt WHERE pt.customer_id=la.customer_id),0),last_updated='2026-12-31 23:59:59+07'
        WHERE la.customer_id=(SELECT customer_id FROM orders WHERE id=v_order);
    END IF;

    -- Representative non-paid lifecycle states and gateway outcomes; no invoice or stock-out
    -- is written for unpaid/cancelled orders, matching the OrderPaid side-effect rules.
    FOR v_i IN 1..4 LOOP
        v_day := make_date(2026,8+v_i,16);
        v_order := md5('seed-edge-order:'||v_i::text)::uuid;
        v_shift := md5('seed-shift:'||v_day::text||':1')::uuid;
        SELECT id,sku_code,sell_price,tax_rate INTO v_sku,v_sku_code,v_price,v_tax
        FROM skus WHERE store_id=v_store ORDER BY sku_code OFFSET (v_i*31) LIMIT 1;
        INSERT INTO orders(id,store_id,shift_id,customer_id,status,currency_code,subtotal,discount_total,tax_total,grand_total,note,created_by,created_at,paid_at,cancel_reason)
        VALUES(v_order,v_store,v_shift,CASE WHEN v_i=1 THEN v_customer ELSE NULL END,
               CASE v_i WHEN 1 THEN 'Cancelled' WHEN 2 THEN 'Confirmed' WHEN 3 THEN 'Confirmed' ELSE 'Draft' END,
               'VND',CASE WHEN v_i=4 THEN 0 ELSE v_price END,0,
               CASE WHEN v_i=4 THEN 0 ELSE round(v_price*v_tax/100,2) END,
               CASE WHEN v_i=4 THEN 0 ELSE v_price+round(v_price*v_tax/100,2) END,
               CASE v_i WHEN 1 THEN 'Khách đổi ý trước thanh toán' WHEN 2 THEN 'Chờ khách hoàn tất BankTransfer' WHEN 3 THEN 'Giao dịch thẻ bị từ chối' ELSE 'Giỏ hàng nháp chưa checkout' END,
               v_cashier,(v_day+time '19:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',NULL,
               CASE WHEN v_i=1 THEN 'Khách yêu cầu hủy trước khi thanh toán' ELSE NULL END)
        ON CONFLICT (id) DO NOTHING;
        IF v_i<4 THEN
            INSERT INTO order_items(id,order_id,sku_id,qty,unit_price,discount_amount,tax_amount,line_total)
            VALUES(md5('seed-edge-item:'||v_i::text)::uuid,v_order,v_sku,1,v_price,0,round(v_price*v_tax/100,2),v_price+round(v_price*v_tax/100,2))
            ON CONFLICT (id) DO NOTHING;
        END IF;
        IF v_i IN (2,3) THEN
            INSERT INTO payments(id,order_id,method,amount,change_amount,transaction_ref,merchant_reference,status,gateway_response_json,paid_at)
            VALUES(md5('seed-edge-payment:'||v_i::text)::uuid,v_order,CASE WHEN v_i=2 THEN 'BankTransfer' ELSE 'Card' END,
                   v_price+round(v_price*v_tax/100,2),NULL,
                   CASE WHEN v_i=3 THEN 'DEMO-DECLINED-20261016' ELSE NULL END,
                   CASE WHEN v_i=2 THEN 'MREF-PENDING-20261116' ELSE NULL END,
                   CASE WHEN v_i=2 THEN 'Pending' ELSE 'Failed' END,
                   CASE WHEN v_i=2 THEN '{"seed":true,"state":"awaiting_webhook"}'::jsonb ELSE '{"seed":true,"decline_code":"insufficient_funds"}'::jsonb END,
                   NULL)
            ON CONFLICT (id) DO NOTHING;
        END IF;
    END LOOP;
    v_day := date '2026-12-21';
    v_order := md5('seed-edge-order:qr-timeout')::uuid;
    v_shift := md5('seed-shift:'||v_day::text||':1')::uuid;
    SELECT id,sku_code,sell_price,tax_rate INTO v_sku,v_sku_code,v_price,v_tax
    FROM skus WHERE store_id=v_store ORDER BY sku_code OFFSET 73 LIMIT 1;
    INSERT INTO orders(id,store_id,shift_id,customer_id,status,currency_code,subtotal,discount_total,tax_total,grand_total,note,created_by,created_at,paid_at,cancel_reason)
    VALUES(v_order,v_store,v_shift,NULL,'Confirmed','VND',v_price,0,round(v_price*v_tax/100,2),v_price+round(v_price*v_tax/100,2),
           'Đơn QR hết thời gian chờ; chưa ghi nhận doanh thu',v_cashier,'2026-12-21 20:10+07',NULL,NULL)
    ON CONFLICT (id) DO NOTHING;
    INSERT INTO order_items(id,order_id,sku_id,qty,unit_price,discount_amount,tax_amount,line_total)
    VALUES(md5('seed-edge-item:qr-timeout')::uuid,v_order,v_sku,1,v_price,0,round(v_price*v_tax/100,2),v_price+round(v_price*v_tax/100,2))
    ON CONFLICT (id) DO NOTHING;
    INSERT INTO payments(id,order_id,method,amount,change_amount,transaction_ref,merchant_reference,status,gateway_response_json,paid_at)
    VALUES(md5('seed-edge-payment:qr-timeout')::uuid,v_order,'BankTransfer',v_price+round(v_price*v_tax/100,2),NULL,NULL,
           'MREF-TIMEOUT-20261221','Timeout','{"seed":true,"state":"expired"}'::jsonb,NULL)
    ON CONFLICT (id) DO NOTHING;

    -- Reconcile the imported opening balance, completed receipts and paid sale-out ledger.
    UPDATE stock_entries se SET qty_on_hand=GREATEST(0,
        COALESCE((SELECT sum(st.qty) FROM stock_transactions st
                    WHERE st.store_id=v_store AND st.sku_id=se.sku_id AND st.type='StockIn'
                      AND (st.note='Seed receipt against completed stock-in voucher'
                           OR st.note='Seed opening balance from 380-product source workbook')),0)
        - COALESCE((SELECT sum(st.qty) FROM stock_transactions st
                    WHERE st.store_id=v_store AND st.sku_id=se.sku_id AND st.type='SaleOut'
                      AND st.note IN ('Seed POS sale transaction','Seed promotion scenario sale')),0)),
        average_cost=(x.value->>'cost')::numeric,last_updated='2026-12-31 23:59:59+07'
    FROM skus s JOIN jsonb_array_elements(v_json) x(value) ON x.value->>'sku'=s.sku_code
    WHERE s.id=se.sku_id AND se.store_id=v_store;

    -- Consume inventory batches oldest-first so remaining batch quantities reconcile with stock.
    UPDATE stock_batches sb SET qty=(x.value->>'opening')::numeric
    FROM skus s JOIN jsonb_array_elements(v_json) x(value) ON x.value->>'sku'=s.sku_code
    WHERE sb.id=md5('seed-stock-batch:'||v_store::text||':'||s.id::text)::uuid AND sb.store_id=v_store AND sb.sku_id=s.id;
    UPDATE stock_batches sb SET qty=i.qty
    FROM generate_series(0,8) n
    JOIN stock_in_voucher_items i ON i.id=md5('seed-stock-voucher-item:'||n::text||':'||i.sku_id::text)::uuid
    WHERE sb.id=md5('seed-receipt-batch:'||n::text||':'||i.sku_id::text)::uuid AND sb.store_id=v_store AND sb.sku_id=i.sku_id;
    WITH seed_batches AS (
        SELECT sb.id,sb.sku_id,sb.qty AS original_qty,sb.received_at,sb.batch_no,
               (sb.id=md5('seed-stock-batch:'||v_store::text||':'||sb.sku_id::text)::uuid) AS opening_batch,
               COALESCE(sum(sb.qty) FILTER (WHERE sb.id<>md5('seed-stock-batch:'||v_store::text||':'||sb.sku_id::text)::uuid)
                   OVER (PARTITION BY sb.sku_id ORDER BY sb.received_at,sb.batch_no ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING),0) AS prior_receipts
        FROM stock_batches sb
        WHERE sb.store_id=v_store AND (sb.id=md5('seed-stock-batch:'||v_store::text||':'||sb.sku_id::text)::uuid
             OR sb.id IN (SELECT md5('seed-receipt-batch:'||n::text||':'||s.id::text)::uuid FROM generate_series(0,8) n CROSS JOIN skus s WHERE s.store_id=v_store))
    ), sales AS (
        SELECT sku_id,sum(qty) sold FROM stock_transactions
        WHERE store_id=v_store AND type='SaleOut' AND note IN ('Seed POS sale transaction','Seed promotion scenario sale') GROUP BY sku_id
    ), opening AS (
        SELECT sku_id,original_qty FROM seed_batches WHERE opening_batch
    )
    UPDATE stock_batches sb SET qty=CASE WHEN b.opening_batch
        THEN GREATEST(0,b.original_qty-COALESCE(s.sold,0))
        ELSE GREATEST(0,b.original_qty-GREATEST(0,COALESCE(s.sold,0)-COALESCE(o.original_qty,0)-b.prior_receipts)) END
    FROM seed_batches b LEFT JOIN sales s ON s.sku_id=b.sku_id LEFT JOIN opening o ON o.sku_id=b.sku_id
    WHERE sb.id=b.id;

    -- Stock counts with approved/pending/draft examples and computed item deltas.
    FOR v_i IN 1..4 LOOP
        v_order := md5('seed-stocktake:'||v_i::text)::uuid;
        v_day := make_date(2026,8+v_i,25);
        INSERT INTO stock_takes(id,store_id,status,created_by,approved_by,note,created_at,approved_at)
        VALUES(v_order,v_store,CASE WHEN v_i=4 THEN 'Draft' WHEN v_i=3 THEN 'Pending' ELSE 'Approved' END,
               v_manager,CASE WHEN v_i<=2 THEN v_owner ELSE NULL END,
               'Kiểm kê định kỳ cuối tháng '||extract(month from v_day)::int,
               (v_day+time '18:00') AT TIME ZONE 'Asia/Ho_Chi_Minh',
               CASE WHEN v_i<=2 THEN ((v_day+time '18:45') AT TIME ZONE 'Asia/Ho_Chi_Minh') ELSE NULL END)
        ON CONFLICT (id) DO NOTHING;
        FOR v_product_row IN SELECT s.id sku_id,s.sku_code FROM skus s WHERE s.store_id=v_store ORDER BY s.sku_code LIMIT 20 LOOP
            INSERT INTO stock_take_items(id,take_id,sku_id,system_qty,actual_qty,note)
            SELECT md5('seed-stocktake-item:'||v_i::text||':'||v_product_row.sku_id::text)::uuid,v_order,v_product_row.sku_id,
                   se.qty_on_hand,se.qty_on_hand+CASE WHEN v_product_row.sku_code ~ '[13579]$' THEN 1 ELSE 0 END,
                   CASE WHEN v_product_row.sku_code ~ '[13579]$' THEN 'Bù thiếu 1 đơn vị sau kiểm đếm' ELSE NULL END
            FROM stock_entries se WHERE se.store_id=v_store AND se.sku_id=v_product_row.sku_id
            ON CONFLICT (id) DO NOTHING;
        END LOOP;
    END LOOP;

    -- Customer support/chat sample, valid conversation/message relations.
    INSERT INTO chat_conversations(id,store_id,customer_id,session_id,message_count,started_at,ended_at)
    VALUES('70000000-0000-4000-8000-000000000001',v_store,v_customer,'demo-session-customer-01',2,'2026-10-12 10:05+07','2026-10-12 10:07+07'),
          ('70000000-0000-4000-8000-000000000002',v_store,v_customer2,'demo-session-customer-02',2,'2026-11-08 16:30+07','2026-11-08 16:32+07')
    ON CONFLICT (id) DO NOTHING;
    INSERT INTO chat_messages(id,conversation_id,sender,content,created_at)
    VALUES('71000000-0000-4000-8000-000000000001','70000000-0000-4000-8000-000000000001','Customer','Cửa hàng còn sữa tươi Vinamilk không?', '2026-10-12 10:05+07'),
          ('71000000-0000-4000-8000-000000000002','70000000-0000-4000-8000-000000000001','Bot','Dạ còn hàng ạ. Anh/chị có thể xem tồn kho tại quầy hoặc đặt giữ hàng.', '2026-10-12 10:06+07'),
          ('71000000-0000-4000-8000-000000000003','70000000-0000-4000-8000-000000000002','Customer','Chương trình thành viên tháng này áp dụng thế nào?', '2026-11-08 16:30+07'),
          ('71000000-0000-4000-8000-000000000004','70000000-0000-4000-8000-000000000002','Bot','Hóa đơn từ 150.000đ được giảm 5% theo ưu đãi tháng 11.', '2026-11-08 16:31+07')
    ON CONFLICT (id) DO NOTHING;

    -- System configuration, translations and audit history are global/store scoped as designed.
    INSERT INTO system_configs(id,store_id,key,value,updated_at)
    VALUES('72000000-0000-4000-8000-000000000001',v_store,'pos.receipt.paper_width','80','2026-08-20+07'),
          ('72000000-0000-4000-8000-000000000002',v_store,'pos.inventory.low_stock_alert','true','2026-08-20+07'),
          ('72000000-0000-4000-8000-000000000003',NULL,'loyalty.point_redemption_rate','1000','2026-08-20+07')
    ON CONFLICT DO NOTHING;
    INSERT INTO translations(id,language_code,key,value,updated_at)
    VALUES('73000000-0000-4000-8000-000000000001','vi','order.paid','Đã thanh toán','2026-08-20+07'),
          ('73000000-0000-4000-8000-000000000002','vi','order.cancelled','Đã hủy','2026-08-20+07'),
          ('73000000-0000-4000-8000-000000000003','en','order.paid','Paid','2026-08-20+07'),
          ('73000000-0000-4000-8000-000000000004','en','order.cancelled','Cancelled','2026-08-20+07')
    ON CONFLICT (language_code,key) DO NOTHING;
    INSERT INTO audit_logs(id,store_id,employee_id,action,entity_type,entity_id,description,ip_address,created_at)
    VALUES('74000000-0000-4000-8000-000000000001',v_store,v_manager,'StockInCompleted','StockInVoucher',md5('seed-stock-voucher:0')::uuid,'Hoàn tất nhận hàng theo lịch nhập tháng 9','192.168.1.10','2026-09-01 06:45+07'),
          ('74000000-0000-4000-8000-000000000002',v_store,v_owner,'StockTakeApproved','StockTake',md5('seed-stocktake:1')::uuid,'Duyệt kiểm kê cuối tháng 9','192.168.1.2','2026-09-25 18:45+07')
    ON CONFLICT (id) DO NOTHING;

    -- RefreshTokens has no active demo credentials; seed only revoked/expired audit examples.
    INSERT INTO refresh_tokens(id,employee_id,token_hash,expires_at,revoked_at,created_at)
    VALUES('75000000-0000-4000-8000-000000000001',v_cashier,'seed-revoked-token-hash-cashier-2026',
           '2026-09-01+07','2026-09-01+07','2026-08-31+07'),
          ('75000000-0000-4000-8000-000000000002',v_manager,'seed-revoked-token-hash-manager-2026',
           '2026-10-01+07','2026-10-01+07','2026-09-30+07')
    ON CONFLICT (token_hash) DO NOTHING;

    RAISE NOTICE 'Seed complete: % paid orders, all 380 source SKUs verified, 2026-09-01..2026-12-31.',v_order_count;
END;
$seed$;

-- Complete every PromotionType supported by PromotionEngine and add paid sample orders
-- that exercise item %, fixed item, buy-X-get-Y, fixed-cart, happy-hour and the existing cart-% campaigns.
DO $promotion_seed$
DECLARE
    v_store uuid;
    v_manager uuid;
    v_cashier uuid;
    v_register uuid;
    v_customer uuid;
    v_member_tier uuid;
    v_normal uuid;
    v_silver uuid;
    v_gold uuid;
    v_vip uuid;
    v_sku uuid;
    v_target_sku uuid;
    v_category uuid;
    v_target_category uuid;
    v_promotion uuid;
    v_voucher uuid;
    v_order uuid;
    v_shift uuid;
    v_day date;
    v_month integer;
    v_qty numeric(18,3);
    v_price numeric(18,2);
    v_rate numeric(18,2);
    v_gross numeric(18,2);
    v_discount numeric(18,2);
    v_tax numeric(18,2);
    v_total numeric(18,2);
    v_paid_at timestamptz;
    v_invoice_sequence bigint;
    v_invoice_no text;
    v_campaign_code text;
    v_sample record;
BEGIN
    IF EXISTS(SELECT 1 FROM system_configs WHERE key='demo.dataset.version' AND value='2026.2' AND store_id IS NULL) THEN RETURN; END IF;
    SELECT id INTO v_store FROM stores WHERE name='Cửa Hàng Trung Tâm' ORDER BY created_at LIMIT 1;
    SELECT id INTO v_manager FROM employees WHERE username='store_manager' LIMIT 1;
    SELECT id INTO v_cashier FROM employees WHERE username='cashier01' LIMIT 1;
    SELECT id INTO v_register FROM pos_registers WHERE store_id=v_store AND code='POS-01' LIMIT 1;
    SELECT id INTO v_normal FROM member_tiers WHERE name='Normal';
    SELECT id INTO v_silver FROM member_tiers WHERE name='Silver';
    SELECT id INTO v_gold FROM member_tiers WHERE name='Gold';
    SELECT id INTO v_vip FROM member_tiers WHERE name='VIP';

    -- Add SKU-fixed, buy-X-get-Y, cart-fixed and happy-hour campaigns each month.
    FOR v_month IN 9..12 LOOP
        SELECT s.id,p.category_id INTO v_sku,v_category
        FROM skus s JOIN products p ON p.id=s.product_id
        JOIN stock_entries se ON se.store_id=s.store_id AND se.sku_id=s.id
        WHERE s.store_id=v_store AND s.is_active AND se.qty_on_hand>=5
          AND EXISTS (SELECT 1 FROM stock_batches b WHERE b.store_id=s.store_id AND b.sku_id=s.id AND b.qty>=5)
        ORDER BY s.sku_code OFFSET ((v_month-9)*3) LIMIT 1;
        IF v_sku IS NULL THEN RAISE EXCEPTION 'No stocked SKU available for promotion scenario'; END IF;

        v_promotion := md5('seed-fixed-sku:2026:'||v_month::text)::uuid;
        INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
        VALUES(v_promotion,v_store,'Giảm 5.000đ mỗi sản phẩm - tháng '||v_month,'FixedSku',5000,0,30000,NULL,45,FALSE,FALSE,'SKU','Active',
               make_timestamptz(2026,v_month,1,0,0,0,'Asia/Ho_Chi_Minh'),
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh',v_manager,
               make_timestamptz(2026,v_month,1,8,0,0,'Asia/Ho_Chi_Minh'))
        ON CONFLICT (id) DO NOTHING;
        INSERT INTO promotion_targets(id,promotion_id,category_id,sku_id)
        VALUES(md5('seed-fixed-target:2026:'||v_month::text)::uuid,v_promotion,NULL,v_sku)
        ON CONFLICT (id) DO NOTHING;

        v_promotion := md5('seed-buyxgety:2026:'||v_month::text)::uuid;
        INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
        VALUES(v_promotion,v_store,'Mua 2 tặng 1 cùng sản phẩm - tháng '||v_month,'BuyXGetY',0,0,200000,
               '{"BuyQuantity":2,"GetQuantity":1,"FreeSkuId":null,"DiscountPercent":100}',60,FALSE,FALSE,'SKU','Active',
               make_timestamptz(2026,v_month,1,0,0,0,'Asia/Ho_Chi_Minh'),
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh',v_manager,
               make_timestamptz(2026,v_month,1,8,0,0,'Asia/Ho_Chi_Minh'))
        ON CONFLICT (id) DO NOTHING;
        INSERT INTO promotion_targets(id,promotion_id,category_id,sku_id)
        VALUES(md5('seed-buyxgety-target:2026:'||v_month::text)::uuid,v_promotion,NULL,v_sku)
        ON CONFLICT (id) DO NOTHING;
        v_campaign_code := 'MUA2TANG1-2026-'||lpad(v_month::text,2,'0');
        INSERT INTO vouchers(id,promotion_id,code,max_uses,used_count,per_customer_limit,is_active,expires_at)
        VALUES(md5('seed-buyxgety-voucher:2026:'||v_month::text)::uuid,v_promotion,v_campaign_code,500,0,2,TRUE,
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh')
        ON CONFLICT (code) DO NOTHING;

        v_promotion := md5('seed-cartfixed:2026:'||v_month::text)::uuid;
        INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
        VALUES(v_promotion,v_store,'Giảm 15.000đ cho đơn từ 100.000đ - tháng '||v_month,'CartFixed',15000,100000,15000,NULL,35,FALSE,FALSE,'All','Active',
               make_timestamptz(2026,v_month,1,0,0,0,'Asia/Ho_Chi_Minh'),
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh',v_manager,
               make_timestamptz(2026,v_month,1,8,0,0,'Asia/Ho_Chi_Minh'))
        ON CONFLICT (id) DO NOTHING;
        v_campaign_code := 'GIAM15K-2026-'||lpad(v_month::text,2,'0');
        INSERT INTO vouchers(id,promotion_id,code,max_uses,used_count,per_customer_limit,is_active,expires_at)
        VALUES(md5('seed-cartfixed-voucher:2026:'||v_month::text)::uuid,v_promotion,v_campaign_code,500,0,2,TRUE,
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh')
        ON CONFLICT (code) DO NOTHING;

        v_promotion := md5('seed-happyhour:2026:'||v_month::text)::uuid;
        INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
        VALUES(v_promotion,v_store,'Happy Hour 14:00-17:00 giảm 10% - tháng '||v_month,'HappyHour',10,0,50000,
               '{"StartTime":"14:00:00","EndTime":"17:00:00","DaysOfWeek":[1,2,3,4,5,6]}',55,FALSE,FALSE,'Category','Active',
               make_timestamptz(2026,v_month,1,0,0,0,'Asia/Ho_Chi_Minh'),
               (make_date(2026,v_month,1)+interval '1 month - 1 second') AT TIME ZONE 'Asia/Ho_Chi_Minh',v_manager,
               make_timestamptz(2026,v_month,1,8,0,0,'Asia/Ho_Chi_Minh'))
        ON CONFLICT (id) DO NOTHING;
        INSERT INTO promotion_targets(id,promotion_id,category_id,sku_id)
        VALUES(md5('seed-happyhour-target:2026:'||v_month::text)::uuid,v_promotion,v_category,NULL)
        ON CONFLICT (id) DO NOTHING;
    END LOOP;

    -- One paid order for each line/cart promotion family not represented by the 275 cart-percent orders.
    FOR v_sample IN
        SELECT * FROM (VALUES
          ('PercentSku','seed-product-promotion:2026:9',DATE '2026-09-22',1,NULL::text,NULL::text),
          ('FixedSku','seed-fixed-sku:2026:10',DATE '2026-10-20',2,NULL::text,NULL::text),
          ('BuyXGetY','seed-buyxgety:2026:11',DATE '2026-11-20',3,'MUA2TANG1-2026-11','CUS00000001'),
          ('CartFixed','seed-cartfixed:2026:12',DATE '2026-12-22',3,'GIAM15K-2026-12','CUS00000002'),
          ('HappyHour','seed-happyhour:2026:12',DATE '2026-12-23',2,NULL::text,NULL::text)
        ) AS samples(kind,promotion_key,sale_day,quantity,voucher_code,customer_barcode)
    LOOP
        v_order := md5('seed-promotion-example:'||v_sample.kind)::uuid;
        IF EXISTS (SELECT 1 FROM orders WHERE id=v_order) THEN CONTINUE; END IF;
        v_promotion := md5(v_sample.promotion_key)::uuid;
        v_target_sku := (SELECT pt.sku_id FROM promotion_targets pt WHERE pt.promotion_id=v_promotion ORDER BY pt.id LIMIT 1);
        v_target_category := (SELECT pt.category_id FROM promotion_targets pt WHERE pt.promotion_id=v_promotion ORDER BY pt.id LIMIT 1);
        v_qty := v_sample.quantity;
        SELECT s.id,s.sell_price,s.tax_rate INTO v_sku,v_price,v_rate
        FROM skus s JOIN products p ON p.id=s.product_id
        JOIN stock_entries se ON se.store_id=s.store_id AND se.sku_id=s.id
        WHERE s.store_id=v_store AND s.is_active AND se.qty_on_hand>=v_qty
          AND (v_target_sku IS NULL OR s.id=v_target_sku)
          AND (v_target_category IS NULL OR p.category_id=v_target_category)
          AND (v_sample.kind<>'CartFixed' OR s.sell_price*v_qty>=100000)
          AND EXISTS (SELECT 1 FROM stock_batches b WHERE b.store_id=s.store_id AND b.sku_id=s.id AND b.qty>=v_qty)
        ORDER BY s.sku_code LIMIT 1;
        IF v_sku IS NULL THEN RAISE EXCEPTION 'No stocked eligible SKU for promotion scenario %',v_sample.kind; END IF;

        v_gross := v_price*v_qty;
        v_discount := CASE v_sample.kind
            WHEN 'PercentSku' THEN round(v_gross*0.05,2)
            WHEN 'FixedSku' THEN least(v_gross,5000*v_qty)
            WHEN 'BuyXGetY' THEN v_price
            WHEN 'CartFixed' THEN least(v_gross,15000)
            WHEN 'HappyHour' THEN round(v_gross*0.10,2)
        END;
        SELECT value INTO v_rate FROM promotions WHERE id=v_promotion;
        IF v_sample.kind='HappyHour' THEN
            v_discount := round(v_gross*(v_rate/100),2);
        ELSIF v_sample.kind='PercentSku' THEN
            v_discount := round(v_gross*(v_rate/100),2);
        END IF;
        v_tax := round((v_gross-v_discount)*((SELECT tax_rate FROM skus WHERE id=v_sku)/100),2);
        v_total := v_gross-v_discount+v_tax;
        v_day := v_sample.sale_day;
        v_paid_at := ((v_day+CASE WHEN v_sample.kind='HappyHour' THEN time '15:30' ELSE time '12:00' END) AT TIME ZONE 'Asia/Ho_Chi_Minh');
        v_shift := md5('seed-shift:'||v_day::text||':1')::uuid;
        v_customer := CASE WHEN v_sample.customer_barcode IS NULL THEN NULL ELSE (SELECT id FROM customers WHERE barcode=v_sample.customer_barcode) END;
        v_voucher := CASE WHEN v_sample.voucher_code IS NULL THEN NULL ELSE (SELECT id FROM vouchers WHERE code=v_sample.voucher_code) END;

        INSERT INTO orders(id,store_id,shift_id,customer_id,status,currency_code,subtotal,discount_total,tax_total,grand_total,note,applied_voucher_id,applied_voucher_code,created_by,created_at,paid_at,cancel_reason)
        VALUES(v_order,v_store,v_shift,v_customer,'Paid','VND',v_gross,v_discount,v_tax,v_total,
               'Seed promotion example: '||v_sample.kind,v_voucher,v_sample.voucher_code,v_cashier,v_paid_at,v_paid_at,NULL);
        INSERT INTO order_items(id,order_id,sku_id,qty,unit_price,discount_amount,tax_amount,line_total)
        VALUES(md5('seed-promotion-example-item:'||v_sample.kind)::uuid,v_order,v_sku,v_qty,v_price,v_discount,v_tax,v_gross-v_discount+v_tax);
        INSERT INTO order_discounts(id,order_id,promotion_id,voucher_id,discount_amount,description,applied_at)
        VALUES(md5('seed-promotion-example-discount:'||v_sample.kind)::uuid,v_order,v_promotion,v_voucher,v_discount,
               CASE v_sample.kind WHEN 'BuyXGetY' THEN 'Mua 2 tặng 1' WHEN 'FixedSku' THEN 'Giảm cố định theo SKU' WHEN 'CartFixed' THEN 'Giảm cố định toàn đơn' WHEN 'HappyHour' THEN 'Khung giờ vàng 15:30' ELSE 'Giảm phần trăm theo SKU' END,v_paid_at);
        IF v_voucher IS NOT NULL THEN
            INSERT INTO voucher_usages(id,voucher_id,customer_id,order_id,used_at)
            VALUES(md5('seed-promotion-example-voucher-use:'||v_sample.kind)::uuid,v_voucher,v_customer,v_order,v_paid_at);
            UPDATE vouchers SET used_count=(SELECT count(*) FROM voucher_usages WHERE voucher_id=v_voucher) WHERE id=v_voucher;
        END IF;
        INSERT INTO payments(id,order_id,method,amount,change_amount,transaction_ref,merchant_reference,status,gateway_response_json,paid_at)
        VALUES(md5('seed-promotion-example-payment:'||v_sample.kind)::uuid,v_order,'Cash',v_total,NULL,NULL,NULL,'Success',NULL,v_paid_at);
        INSERT INTO stock_transactions(id,store_id,sku_id,type,qty,unit_cost,order_id,stock_in_voucher_id,note,created_by,created_at)
        SELECT md5('seed-promotion-example-stock-tx:'||v_sample.kind)::uuid,v_store,v_sku,'SaleOut',v_qty,s.cost_price,v_order,NULL,'Seed promotion scenario sale',v_cashier,v_paid_at
        FROM skus s WHERE s.id=v_sku;
        UPDATE stock_entries SET qty_on_hand=qty_on_hand-v_qty,last_updated=v_paid_at WHERE store_id=v_store AND sku_id=v_sku;
        UPDATE stock_batches SET qty=qty-v_qty WHERE id=(SELECT b.id FROM stock_batches b WHERE b.store_id=v_store AND b.sku_id=v_sku AND b.qty>=v_qty ORDER BY b.expiry_date NULLS LAST,b.received_at LIMIT 1);

        INSERT INTO invoice_sequences(store_id,invoice_date,last_value) VALUES(v_store,v_day,1)
        ON CONFLICT (store_id,invoice_date) DO UPDATE SET last_value=invoice_sequences.last_value+1
        RETURNING last_value INTO v_invoice_sequence;
        SELECT 'HD-'||code||'-'||to_char(v_day,'YYYYMMDD')||'-'||lpad(v_invoice_sequence::text,6,'0') INTO v_invoice_no FROM stores WHERE id=v_store;
        INSERT INTO invoices(id,order_id,invoice_no,buyer_name,buyer_tax_code,buyer_address,total_before_tax,tax_amount,grand_total,issued_at)
        VALUES(md5('seed-promotion-example-invoice:'||v_sample.kind)::uuid,v_order,v_invoice_no,
               (SELECT name FROM customers WHERE id=v_customer),NULL,NULL,v_gross-v_discount,v_tax,v_total,v_paid_at);

        IF v_customer IS NOT NULL THEN
            UPDATE customers SET total_spending=total_spending+v_total,
                member_tier_id=CASE WHEN total_spending+v_total>=30000000 THEN v_vip WHEN total_spending+v_total>=15000000 THEN v_gold WHEN total_spending+v_total>=5000000 THEN v_silver ELSE v_normal END
            WHERE id=v_customer;
            SELECT mt.point_rate INTO v_rate FROM customers c JOIN member_tiers mt ON mt.id=c.member_tier_id WHERE c.id=v_customer;
            INSERT INTO point_transactions(id,customer_id,order_id,type,points,note,created_at)
            VALUES(md5('seed-promotion-example-points:'||v_sample.kind)::uuid,v_customer,v_order,'Earn',round((v_total*COALESCE(v_rate,0.01))/1000.0,2),'Điểm từ đơn hàng khuyến mãi',v_paid_at);
            UPDATE loyalty_accounts SET points_balance=(SELECT COALESCE(sum(CASE WHEN type='Redeem' THEN -points ELSE points END),0) FROM point_transactions WHERE customer_id=v_customer),last_updated=v_paid_at
            WHERE customer_id=v_customer;
        END IF;
    END LOOP;
END;
$promotion_seed$;

-- ===== Copy the complete branch graph to CH02..CH05 =====
CREATE TEMP TABLE _demo_rows(table_name text,source_id uuid,data jsonb,PRIMARY KEY(table_name,source_id)) ON COMMIT DROP;
CREATE TEMP TABLE _demo_map(source_id uuid PRIMARY KEY,target_id uuid NOT NULL) ON COMMIT DROP;
CREATE TEMP TABLE _demo_pending(table_name text PRIMARY KEY) ON COMMIT DROP;
CREATE TEMP TABLE _demo_edges ON COMMIT DROP AS
SELECT child.relname::text child_table,a.attname::text child_column,parent.relname::text parent_table
FROM pg_constraint c JOIN pg_class child ON child.oid=c.conrelid
JOIN pg_namespace n ON n.oid=child.relnamespace JOIN pg_class parent ON parent.oid=c.confrelid
JOIN pg_attribute a ON a.attrelid=child.oid AND a.attnum=c.conkey[1]
WHERE c.contype='f' AND n.nspname='public' AND array_length(c.conkey,1)=1;

CREATE OR REPLACE FUNCTION pg_temp.demo_remap(value jsonb) RETURNS jsonb LANGUAGE plpgsql AS $fn$
DECLARE k text; v jsonb; result jsonb; mapped uuid;
BEGIN
    CASE jsonb_typeof(value)
    WHEN 'object' THEN
        result := '{}'::jsonb;
        FOR k,v IN SELECT * FROM jsonb_each(value) LOOP
            result := result||jsonb_build_object(k,pg_temp.demo_remap(v));
        END LOOP;
        RETURN result;
    WHEN 'array' THEN
        SELECT COALESCE(jsonb_agg(pg_temp.demo_remap(x)),'[]'::jsonb) INTO result FROM jsonb_array_elements(value) x;
        RETURN result;
    WHEN 'string' THEN
        IF value#>>'{}' ~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' THEN
            SELECT target_id INTO mapped FROM _demo_map WHERE source_id=(value#>>'{}')::uuid;
            IF mapped IS NOT NULL THEN RETURN to_jsonb(mapped); END IF;
        END IF;
    ELSE NULL;
    END CASE;
    RETURN value;
END;
$fn$;

DO $branches$
DECLARE
    source_store uuid; target record; item record; edge record; row_value jsonb; batch jsonb;
    names text; changed integer; affected integer; selected_table text;
    excluded text[] := ARRAY['stores','employees','roles','resources','permissions','role_permissions','customers','suppliers',
        'member_tiers','loyalty_accounts','refresh_tokens','translations','__EFMigrationsHistory'];
BEGIN
    IF EXISTS (SELECT 1 FROM system_configs WHERE key='demo.dataset.version' AND value='2026.2' AND store_id IS NULL) THEN RETURN; END IF;
    SELECT id INTO source_store FROM stores WHERE code='CH01';
    FOR item IN SELECT c.table_name FROM information_schema.columns c WHERE c.table_schema='public' AND c.column_name='store_id'
        AND NOT c.table_name=ANY(excluded) AND EXISTS(SELECT 1 FROM information_schema.columns x WHERE x.table_schema='public' AND x.table_name=c.table_name AND x.column_name='id') LOOP
        EXECUTE format('INSERT INTO _demo_rows SELECT %L,t.id,to_jsonb(t) FROM %I t WHERE store_id=$1 ON CONFLICT DO NOTHING',item.table_name,item.table_name) USING source_store;
    END LOOP;
    LOOP
        changed := 0;
        FOR edge IN SELECT * FROM _demo_edges WHERE NOT child_table=ANY(excluded)
            AND EXISTS(SELECT 1 FROM information_schema.columns c WHERE c.table_schema='public' AND c.table_name=child_table AND c.column_name='id') LOOP
            EXECUTE format('INSERT INTO _demo_rows SELECT %L,t.id,to_jsonb(t) FROM %I t JOIN _demo_rows p ON p.source_id=t.%I AND p.table_name=%L ON CONFLICT DO NOTHING',
                edge.child_table,edge.child_table,edge.child_column,edge.parent_table);
            GET DIAGNOSTICS affected=ROW_COUNT; changed:=changed+affected;
        END LOOP;
        EXIT WHEN changed=0;
    END LOOP;
    FOR target IN SELECT * FROM stores WHERE code IN ('CH02','CH03','CH04','CH05') ORDER BY code LOOP
        TRUNCATE _demo_map;
        INSERT INTO _demo_map SELECT DISTINCT source_id,md5('demo-branch:'||target.code||':'||source_id::text)::uuid FROM _demo_rows;
        INSERT INTO _demo_map VALUES(source_store,target.id)
            ON CONFLICT(source_id) DO UPDATE SET target_id=excluded.target_id;
        INSERT INTO _demo_map
        SELECT s.id,t.id FROM employees s JOIN employees t ON
            (s.username='owner' AND t.username='owner') OR
            (s.username='store_manager' AND t.username='manager'||right(target.code,2)) OR
            (s.username='cashier01' AND t.username='cashier'||lpad(((right(target.code,2)::int-1)*3+1)::text,2,'0'))
        WHERE s.username IN ('owner','store_manager','cashier01')
        ON CONFLICT(source_id) DO UPDATE SET target_id=excluded.target_id;
        -- The original script already creates CH02/POS-01: map that natural key.
        INSERT INTO _demo_map SELECT r.source_id,reg.id FROM _demo_rows r
        JOIN pos_registers reg ON reg.store_id=target.id AND reg.code=r.data->>'code'
        WHERE r.table_name='pos_registers'
        ON CONFLICT(source_id) DO UPDATE SET target_id=excluded.target_id;
        INSERT INTO _demo_pending SELECT DISTINCT table_name FROM _demo_rows;
        WHILE EXISTS(SELECT 1 FROM _demo_pending) LOOP
            SELECT p.table_name INTO selected_table FROM _demo_pending p
            WHERE NOT EXISTS(SELECT 1 FROM _demo_edges e JOIN _demo_pending parent ON parent.table_name=e.parent_table
                WHERE e.child_table=p.table_name AND e.parent_table<>p.table_name)
            ORDER BY p.table_name LIMIT 1;
            IF selected_table IS NULL THEN RAISE EXCEPTION 'Unexpected cycle in demo relationship graph'; END IF;
            batch := '[]'::jsonb;
            FOR item IN SELECT data FROM _demo_rows WHERE table_name=selected_table ORDER BY source_id LOOP
                row_value:=pg_temp.demo_remap(item.data);
                IF selected_table='invoices' THEN
                    row_value:=jsonb_set(row_value,'{invoice_no}',to_jsonb(replace(row_value->>'invoice_no','HD-CH01-','HD-'||target.code||'-')));
                ELSIF selected_table='vouchers' THEN
                    row_value:=jsonb_set(row_value,'{code}',to_jsonb(target.code||'-'||(row_value->>'code')));
                ELSIF selected_table='orders' AND row_value->>'applied_voucher_code' IS NOT NULL THEN
                    row_value:=jsonb_set(row_value,'{applied_voucher_code}',to_jsonb(target.code||'-'||(row_value->>'applied_voucher_code')));
                ELSIF selected_table='payments' THEN
                    IF row_value->>'merchant_reference' IS NOT NULL THEN row_value:=jsonb_set(row_value,'{merchant_reference}',to_jsonb('POS'||upper(substr(md5(target.code||':'||(row_value->>'merchant_reference')),1,20)))); END IF;
                    IF row_value->>'transaction_ref' IS NOT NULL THEN row_value:=jsonb_set(row_value,'{transaction_ref}',to_jsonb(target.code||'-'||(row_value->>'transaction_ref'))); END IF;
                ELSIF selected_table='chat_conversations' THEN
                    row_value:=jsonb_set(row_value,'{session_id}',to_jsonb(target.code||'-'||(row_value->>'session_id')));
                END IF;
                batch:=batch||jsonb_build_array(row_value);
            END LOOP;
            SELECT string_agg(quote_ident(column_name),',' ORDER BY ordinal_position) INTO names FROM information_schema.columns
            WHERE table_schema='public' AND table_name=selected_table AND is_generated='NEVER';
            EXECUTE format('INSERT INTO %I (%s) SELECT %s FROM jsonb_populate_recordset(NULL::%I,$1) ON CONFLICT DO NOTHING',selected_table,names,names,selected_table) USING batch;
            DELETE FROM _demo_pending WHERE table_name=selected_table;
        END LOOP;
        INSERT INTO invoice_sequences(store_id,invoice_date,last_value)
        SELECT target.id,invoice_date,last_value FROM invoice_sequences WHERE store_id=source_store
        ON CONFLICT(store_id,invoice_date) DO NOTHING;
    END LOOP;
    -- Give all three cashiers historical shifts/orders, retaining branch ownership.
    WITH ranked AS (
        SELECT sh.id,st.code,row_number() OVER(PARTITION BY sh.store_id ORDER BY sh.opened_at,sh.id) n
        FROM shifts sh JOIN stores st ON st.id=sh.store_id JOIN employees e ON e.id=sh.employee_id
        JOIN roles r ON r.id=e.role_id WHERE st.code IN ('CH01','CH02','CH03','CH04','CH05') AND r.name='Cashier'
    )
    UPDATE shifts sh SET employee_id=e.id FROM ranked x JOIN employees e
        ON e.username='cashier'||lpad(((right(x.code,2)::int-1)*3+1+((x.n-1)%3))::text,2,'0') WHERE sh.id=x.id;
    UPDATE orders o SET created_by=sh.employee_id FROM shifts sh WHERE sh.id=o.shift_id;
    UPDATE customers c SET total_spending=COALESCE((SELECT sum(grand_total) FROM orders WHERE customer_id=c.id AND status='Paid'),0)
    WHERE c.phone LIKE '090800000%';
    UPDATE customers c SET member_tier_id=(SELECT mt.id FROM member_tiers mt WHERE mt.min_spending<=c.total_spending ORDER BY mt.min_spending DESC LIMIT 1)
    WHERE c.phone LIKE '090800000%';
    UPDATE loyalty_accounts a SET points_balance=COALESCE((SELECT sum(CASE WHEN type='Redeem' THEN -points ELSE points END) FROM point_transactions WHERE customer_id=a.customer_id),0)
    WHERE EXISTS(SELECT 1 FROM customers c WHERE c.id=a.customer_id AND c.phone LIKE '090800000%');
    UPDATE shifts sh SET closing_cash=sh.opening_cash+COALESCE((SELECT sum(p.amount-COALESCE(p.change_amount,0)) FROM payments p JOIN orders o ON o.id=p.order_id
        WHERE o.shift_id=sh.id AND p.status='Success' AND p.method='Cash'),0),
        closed_at=GREATEST(sh.closed_at,COALESCE((SELECT max(o.created_at)+interval '10 minutes' FROM orders o WHERE o.shift_id=sh.id),sh.closed_at))
    WHERE sh.status='Closed';
    UPDATE shifts sh SET actual_cash=sh.closing_cash+((extract(doy FROM sh.opened_at)::int%5)-2)*10000 WHERE sh.status='Closed';
END;
$branches$;

-- ===== Current promotions, shelves, SKU locations and picking examples =====
DO $enrich$
DECLARE
    st record; cat record; sku record; cashier record; k integer; z integer; shelf_no integer;
    manager_id uuid; layout_id uuid; zone_id uuid; shelf_id uuid; level_id uuid; placement_id uuid;
    promotion_id uuid; x integer; y integer; pick_id uuid; p record; shift_id uuid; proposal_id uuid;
    sku_number integer; total_shelves integer;
BEGIN
    IF EXISTS(SELECT 1 FROM system_configs WHERE key='demo.dataset.version' AND value='2026.2' AND store_id IS NULL) THEN RETURN; END IF;
    FOR st IN SELECT * FROM stores WHERE code IN ('CH01','CH02','CH03','CH04','CH05') ORDER BY code LOOP
        SELECT e.id INTO manager_id FROM employees e JOIN roles r ON r.id=e.role_id WHERE e.store_id=st.id AND r.name='StoreManager' LIMIT 1;
        -- A single shared receipt renderer reads these per-store header/footer fields.
        UPDATE stores SET tax_code='031000000'||right(code,1),receipt_header='ORAPOS DEMO — '||name,
            receipt_footer='Cảm ơn quý khách! Hóa đơn dữ liệu demo của '||code||'.' WHERE id=st.id;
        INSERT INTO system_configs(id,store_id,key,value,updated_at) VALUES
            (md5('demo-paper:'||st.code)::uuid,st.id,'pos.receipt.paper_width','80',now()),
            (md5('demo-stock-alert:'||st.code)::uuid,st.id,'pos.inventory.low_stock_alert','true',now())
        ON CONFLICT DO NOTHING;
        -- 90+ distinct promotional SKUs: 30 per family, plus category/time/cart offers.
        FOR k IN 1..6 LOOP
            promotion_id:=md5('demo-current-promotion:'||st.code||':'||k)::uuid;
            INSERT INTO promotions(id,store_id,name,type,value,min_order_amount,max_discount_amount,conditions_json,priority,is_stackable,is_exclusive,applies_to,status,valid_from,valid_to,created_by,created_at)
            VALUES(promotion_id,st.id,st.code||' — '||CASE k WHEN 1 THEN 'Giảm 8% nhóm 30 sản phẩm' WHEN 2 THEN 'Giảm 3.000đ nhóm 30 sản phẩm'
                WHEN 3 THEN 'Mua 2 tặng 1 nhóm 30 sản phẩm' WHEN 4 THEN 'Giảm 20.000đ đơn từ 200.000đ' WHEN 5 THEN 'Happy Hour 14–17h giảm 10%' ELSE 'Giảm 5% hóa đơn từ 100.000đ' END,
                CASE k WHEN 1 THEN 'PercentSku' WHEN 2 THEN 'FixedSku' WHEN 3 THEN 'BuyXGetY' WHEN 4 THEN 'CartFixed' WHEN 5 THEN 'HappyHour' ELSE 'CartPercent' END,
                CASE k WHEN 1 THEN 8 WHEN 2 THEN 3000 WHEN 3 THEN 0 WHEN 4 THEN 20000 WHEN 5 THEN 10 ELSE 5 END,
                CASE k WHEN 4 THEN 200000 WHEN 6 THEN 100000 ELSE 0 END,100000,
                CASE k WHEN 3 THEN '{"BuyQuantity":2,"GetQuantity":1,"FreeSkuId":null,"DiscountPercent":100}'::jsonb
                    WHEN 5 THEN '{"StartTime":"14:00:00","EndTime":"17:00:00","DaysOfWeek":[0,1,2,3,4,5,6]}'::jsonb ELSE NULL END,
                20+k,FALSE,FALSE,CASE WHEN k<=3 THEN 'SKU' WHEN k=5 THEN 'Category' ELSE 'All' END,'Active',
                date_trunc('day',now())-interval '30 days',date_trunc('day',now())+interval '180 days',manager_id,now());
            IF k<=3 THEN
                INSERT INTO promotion_targets(id,promotion_id,category_id,sku_id)
                SELECT md5('demo-target:'||promotion_id::text||':'||s.id::text)::uuid,promotion_id,NULL,s.id
                FROM (SELECT id FROM skus WHERE store_id=st.id ORDER BY sku_code OFFSET (k-1)*30 LIMIT 30) s;
            ELSIF k=5 THEN
                INSERT INTO promotion_targets(id,promotion_id,category_id,sku_id)
                SELECT md5('demo-target:'||promotion_id::text||':'||c.id::text)::uuid,promotion_id,c.id,NULL
                FROM (SELECT id FROM categories WHERE store_id=st.id ORDER BY name LIMIT 3) c;
            END IF;
            IF k IN (3,4,6) THEN
                INSERT INTO vouchers(id,promotion_id,code,max_uses,used_count,per_customer_limit,is_active,expires_at)
                VALUES(md5('demo-voucher:'||promotion_id::text)::uuid,promotion_id,st.code||'-DEMO-'||k,1000,0,10,TRUE,date_trunc('day',now())+interval '180 days');
            END IF;
        END LOOP;
        FOR k IN 1..2 LOOP
            layout_id:=md5('demo-layout:'||st.code||':'||k)::uuid;
            INSERT INTO store_layouts(id,store_id,version_number,name,grid_width,grid_height,status,revision,created_by,created_at,updated_at,published_by,published_at)
            VALUES(layout_id,st.id,k,st.name||CASE k WHEN 1 THEN ' — Sơ đồ đang dùng' ELSE ' — Bản chỉnh sửa' END,26,22,
                CASE k WHEN 1 THEN 'Active' ELSE 'Draft' END,1,manager_id,now(),now(),CASE WHEN k=1 THEN manager_id END,CASE WHEN k=1 THEN now() END);
            INSERT INTO store_layout_cells(id,layout_id,x,y,cell_type,traversal_cost)
            SELECT md5('demo-cell:'||layout_id::text||':'||gx||':'||gy)::uuid,layout_id,gx,gy,
                CASE WHEN gx=0 AND gy=0 THEN 'Entrance' WHEN gx=1 AND gy=0 THEN 'Checkout' ELSE 'Walkway' END,1
            FROM generate_series(0,25) gx CROSS JOIN generate_series(0,21) gy;
            FOR z IN 0..3 LOOP
                zone_id:=md5('demo-zone:'||layout_id::text||':'||z)::uuid;
                INSERT INTO store_zones(id,layout_id,code,name,color,position_x,position_y,width,height,created_at,updated_at)
                VALUES(zone_id,layout_id,'Z'||(z+1),CASE z WHEN 0 THEN 'Thực phẩm & sữa' WHEN 1 THEN 'Đồ uống & bánh kẹo' WHEN 2 THEN 'Gia dụng & chăm sóc' ELSE 'Hàng tiêu dùng' END,
                    CASE z WHEN 0 THEN '#F59E0B' WHEN 1 THEN '#3B82F6' WHEN 2 THEN '#10B981' ELSE '#8B5CF6' END,(z%2)*13,(z/2)*11,13,11,now(),now());
            END LOOP;
            shelf_no:=0;
            FOR cat IN SELECT * FROM categories WHERE store_id=st.id ORDER BY name LOOP
                x:=2+(shelf_no%4)*6; y:=3+(shelf_no/4)*5;
                zone_id:=md5('demo-zone:'||layout_id::text||':'||((CASE WHEN y>=11 THEN 2 ELSE 0 END)+(CASE WHEN x>=13 THEN 1 ELSE 0 END)))::uuid;
                shelf_id:=md5('demo-shelf:'||layout_id::text||':'||cat.id::text)::uuid;
                INSERT INTO shelves(id,layout_id,zone_id,code,name,position_x,position_y,width,height,orientation,status,created_at,updated_at)
                VALUES(shelf_id,layout_id,zone_id,'K'||lpad((shelf_no+1)::text,2,'0'),'Kệ '||cat.name,x,y,2,2,'North','Active',now(),now());
                FOR z IN 1..3 LOOP
                    INSERT INTO shelf_levels(id,shelf_id,level_number,label,sort_order)
                    VALUES(md5('demo-level:'||shelf_id::text||':'||z)::uuid,shelf_id,z,'Tầng '||z,z);
                END LOOP;
                sku_number:=0;
                FOR sku IN SELECT s.* FROM skus s JOIN products pr ON pr.id=s.product_id WHERE s.store_id=st.id AND pr.category_id=cat.id ORDER BY s.sku_code LOOP
                    level_id:=md5('demo-level:'||shelf_id::text||':'||(1+sku_number%3))::uuid;
                    placement_id:=md5('demo-placement:'||layout_id::text||':'||sku.id::text)::uuid;
                    INSERT INTO product_placements(id,shelf_level_id,sku_id,is_primary,note,updated_by,created_at,updated_at)
                    VALUES(placement_id,level_id,sku.id,TRUE,'Vị trí demo '||st.code||' / K'||lpad((shelf_no+1)::text,2,'0'),manager_id,now(),now());
                    IF k=1 THEN
                        INSERT INTO product_placement_histories(id,layout_id,sku_id,action,from_shelf_level_id,to_shelf_level_id,performed_by,note,created_at)
                        VALUES(md5('demo-placement-history:'||placement_id::text)::uuid,layout_id,sku.id,'Assigned',NULL,level_id,manager_id,'Xếp hàng ban đầu cho demo',now());
                    END IF;
                    sku_number:=sku_number+1;
                END LOOP;
                shelf_no:=shelf_no+1;
            END LOOP;
        END LOOP;
        layout_id:=md5('demo-layout:'||st.code||':1')::uuid;
        FOR k IN 1..4 LOOP
            pick_id:=md5('demo-picking:'||st.code||':'||k)::uuid;
            SELECT e.id INTO cashier FROM employees e JOIN roles r ON r.id=e.role_id WHERE e.store_id=st.id AND r.name='Cashier' ORDER BY e.username OFFSET ((k-1)%3) LIMIT 1;
            INSERT INTO picking_orders(id,store_id,layout_id,order_id,assigned_to,status,created_by,created_at,started_at,completed_at)
            VALUES(pick_id,st.id,layout_id,NULL,cashier.id,CASE k WHEN 1 THEN 'Pending' WHEN 2 THEN 'Picking' WHEN 3 THEN 'Completed' ELSE 'Partial' END,
                manager_id,now()-interval '30 minutes',CASE WHEN k>1 THEN now()-interval '20 minutes' END,CASE WHEN k>2 THEN now()-interval '10 minutes' END);
            FOR p IN SELECT pl.id placement,pl.sku_id,sh.code,lev.level_number,zn.name zone_name,
                row_number() OVER(ORDER BY s.sku_code) seq
                FROM product_placements pl JOIN shelf_levels lev ON lev.id=pl.shelf_level_id JOIN shelves sh ON sh.id=lev.shelf_id
                JOIN store_zones zn ON zn.id=sh.zone_id JOIN skus s ON s.id=pl.sku_id
                WHERE sh.layout_id=md5('demo-layout:'||st.code||':1')::uuid AND pl.is_primary ORDER BY s.sku_code LIMIT 3 LOOP
                INSERT INTO picking_order_items(id,picking_order_id,sku_id,requested_qty,picked_qty,status,placement_id,shelf_code_snapshot,level_number_snapshot,zone_name_snapshot,confirmed_at,note)
                VALUES(md5('demo-picking-item:'||pick_id::text||':'||p.seq)::uuid,pick_id,p.sku_id,2,
                    CASE WHEN k=3 OR (k=4 AND p.seq<3) OR (k=2 AND p.seq=1) THEN 2 ELSE 0 END,
                    CASE WHEN k=3 OR (k=4 AND p.seq<3) OR (k=2 AND p.seq=1) THEN 'Picked' WHEN k=4 THEN 'Missing' ELSE 'Pending' END,
                    p.placement,p.code,p.level_number,p.zone_name,CASE WHEN k=3 OR k=4 OR(k=2 AND p.seq=1) THEN now()-interval '10 minutes' END,'Phiếu soạn hàng demo');
            END LOOP;
        END LOOP;
        -- An expired, non-actionable AI proposal, linked to the correct cashier/shift/SKU.
        SELECT sh.id,sh.employee_id INTO shift_id,manager_id FROM shifts sh WHERE sh.store_id=st.id ORDER BY sh.opened_at LIMIT 1;
        proposal_id:=md5('demo-ai-proposal:'||st.code)::uuid;
        INSERT INTO ai_order_proposals(id,employee_id,store_id,shift_id,customer_id,note,status,revision,created_at,expires_at,confirmed_at,committed_order_id,preview_subtotal,preview_discount,preview_tax,preview_total)
        VALUES(proposal_id,manager_id,st.id,shift_id,NULL,'Đề xuất AI mẫu đã hết hạn','Expired',2,now()-interval '1 hour',now()-interval '50 minutes',NULL,NULL,0,0,0,0);
        INSERT INTO ai_order_proposal_items(id,proposal_id,original_query,requested_qty,resolved_sku_id,resolution,product_name_snapshot,sku_code_snapshot,unit_price_snapshot,qty_on_hand_snapshot,selected_by_user)
        SELECT md5('demo-ai-item:'||proposal_id::text||':'||s.id::text)::uuid,proposal_id,left(pr.name,100),2,s.id,'Resolved',pr.name,s.sku_code,s.sell_price,se.qty_on_hand,FALSE
        FROM skus s JOIN products pr ON pr.id=s.product_id JOIN stock_entries se ON se.sku_id=s.id AND se.store_id=st.id WHERE s.store_id=st.id ORDER BY s.sku_code LIMIT 2;
        UPDATE ai_order_proposals ap SET preview_subtotal=x.subtotal,preview_tax=x.tax,preview_total=x.subtotal+x.tax
        FROM (SELECT sum(i.requested_qty*i.unit_price_snapshot) subtotal,
                sum(round(i.requested_qty*i.unit_price_snapshot*s.tax_rate/100,2)) tax
              FROM ai_order_proposal_items i JOIN skus s ON s.id=i.resolved_sku_id
              WHERE i.proposal_id=md5('demo-ai-proposal:'||st.code)::uuid) x
        WHERE ap.id=md5('demo-ai-proposal:'||st.code)::uuid;
    END LOOP;
    INSERT INTO system_configs(id,store_id,key,value,updated_at)
    VALUES(md5('demo-dataset-version')::uuid,NULL,'demo.dataset.version','2026.2',now());
END;
$enrich$;

-- ===== Fail the entire transaction if any relationship/business invariant is broken =====
DO $verify$
DECLARE relation record; violations bigint; st record; item record; expected_pin text; expected_password text;
    secret_value text:=current_setting('orapos.pin_lookup_secret',true);
BEGIN
    FOR relation IN
        SELECT child.relname child_table,parent.relname parent_table,c.conname,
            string_agg(format('ch.%I=pa.%I',ca.attname,pa.attname),' AND ' ORDER BY pos.i) join_sql,
            string_agg(format('ch.%I IS NOT NULL',ca.attname),' AND ' ORDER BY pos.i) nonnull_sql,
            (array_agg(pa.attname ORDER BY pos.i))[1] parent_key
        FROM pg_constraint c JOIN pg_class child ON child.oid=c.conrelid JOIN pg_class parent ON parent.oid=c.confrelid
        JOIN pg_namespace ns ON ns.oid=child.relnamespace
        CROSS JOIN LATERAL generate_subscripts(c.conkey,1) pos(i)
        JOIN pg_attribute ca ON ca.attrelid=child.oid AND ca.attnum=c.conkey[pos.i]
        JOIN pg_attribute pa ON pa.attrelid=parent.oid AND pa.attnum=c.confkey[pos.i]
        WHERE c.contype='f' AND ns.nspname='public'
        GROUP BY child.relname,parent.relname,c.conname
    LOOP
        EXECUTE format('SELECT count(*) FROM %I ch LEFT JOIN %I pa ON %s WHERE %s AND pa.%I IS NULL',
            relation.child_table,relation.parent_table,relation.join_sql,relation.nonnull_sql,relation.parent_key) INTO violations;
        IF violations>0 THEN RAISE EXCEPTION 'Demo FK validation failed: % (% orphan rows)',relation.conname,violations; END IF;
    END LOOP;
    IF (SELECT count(*) FROM stores WHERE code IN ('CH01','CH02','CH03','CH04','CH05'))<>5 THEN RAISE EXCEPTION 'Expected 5 demo stores'; END IF;
    IF (SELECT count(*) FROM resources) < 24 OR (SELECT count(*) FROM permissions)<65 THEN RAISE EXCEPTION 'Current permission catalog incomplete'; END IF;
    FOR st IN SELECT * FROM stores WHERE code IN ('CH01','CH02','CH03','CH04','CH05') LOOP
        IF (SELECT count(*) FROM skus WHERE store_id=st.id)<>380 THEN RAISE EXCEPTION '%: expected 380 SKUs',st.code; END IF;
        IF (SELECT count(*) FROM employees e JOIN roles r ON r.id=e.role_id WHERE e.store_id=st.id AND r.name='Cashier')<>3 THEN RAISE EXCEPTION '%: expected 3 cashiers',st.code; END IF;
        IF (SELECT count(*) FROM employees e JOIN roles r ON r.id=e.role_id WHERE e.store_id=st.id AND r.name='StoreManager')<>1 THEN RAISE EXCEPTION '%: expected 1 manager',st.code; END IF;
        IF (SELECT count(*) FROM pos_registers WHERE store_id=st.id)<2 THEN RAISE EXCEPTION '%: missing registers',st.code; END IF;
        IF (SELECT count(*) FROM store_layouts WHERE store_id=st.id AND status='Active')<>1 THEN RAISE EXCEPTION '%: expected one active layout',st.code; END IF;
        IF (SELECT count(*) FROM product_placements pp JOIN shelf_levels sl ON sl.id=pp.shelf_level_id JOIN shelves sh ON sh.id=sl.shelf_id
            JOIN store_layouts l ON l.id=sh.layout_id WHERE l.store_id=st.id AND l.status='Active' AND pp.is_primary)<>380 THEN RAISE EXCEPTION '%: missing primary SKU locations',st.code; END IF;
        IF (SELECT count(DISTINCT pt.sku_id) FROM promotion_targets pt JOIN promotions p ON p.id=pt.promotion_id
            WHERE p.store_id=st.id AND p.status='Active' AND p.valid_from<=now() AND p.valid_to>now())<90 THEN RAISE EXCEPTION '%: expected 90 currently discounted SKUs',st.code; END IF;
        IF st.receipt_header IS NULL OR st.receipt_footer IS NULL OR st.address IS NULL OR st.tax_code IS NULL THEN RAISE EXCEPTION '%: receipt identity incomplete',st.code; END IF;
    END LOOP;
    SELECT count(*) INTO violations FROM orders o JOIN shifts sh ON sh.id=o.shift_id JOIN employees e ON e.id=o.created_by
        JOIN pos_registers reg ON reg.id=sh.register_id
        WHERE o.store_id<>sh.store_id OR o.store_id<>e.store_id OR sh.store_id<>reg.store_id OR o.created_by<>sh.employee_id;
    IF violations>0 THEN RAISE EXCEPTION 'Order/shift/employee/register branch mismatch: %',violations; END IF;
    SELECT count(*) INTO violations FROM order_items oi JOIN orders o ON o.id=oi.order_id JOIN skus s ON s.id=oi.sku_id WHERE o.store_id<>s.store_id;
    IF violations>0 THEN RAISE EXCEPTION 'Order item SKU belongs to another branch: %',violations; END IF;
    SELECT count(*) INTO violations FROM orders o WHERE o.status='Paid' AND abs(o.grand_total-COALESCE((SELECT sum(p.amount-COALESCE(p.change_amount,0)) FROM payments p WHERE p.order_id=o.id AND p.status='Success'),0))>0.01;
    IF violations>0 THEN RAISE EXCEPTION 'Paid orders do not reconcile with successful payments: %',violations; END IF;
    SELECT count(*) INTO violations FROM invoices i JOIN orders o ON o.id=i.order_id WHERE abs(i.grand_total-o.grand_total)>0.01;
    IF violations>0 THEN RAISE EXCEPTION 'Invoice/order total mismatch: %',violations; END IF;
    SELECT count(*) INTO violations FROM stock_entries se WHERE se.qty_on_hand<0 OR abs(se.qty_on_hand-COALESCE((SELECT sum(qty) FROM stock_batches b WHERE b.store_id=se.store_id AND b.sku_id=se.sku_id),0))>0.001;
    IF violations>0 THEN RAISE EXCEPTION 'Stock summary/batch mismatch or negative stock: %',violations; END IF;
    SELECT count(*) INTO violations FROM product_placements pp JOIN skus s ON s.id=pp.sku_id JOIN shelf_levels sl ON sl.id=pp.shelf_level_id
        JOIN shelves sh ON sh.id=sl.shelf_id JOIN store_layouts l ON l.id=sh.layout_id WHERE s.store_id<>l.store_id;
    IF violations>0 THEN RAISE EXCEPTION 'Product placement belongs to another branch: %',violations; END IF;
    SELECT count(*) INTO violations FROM promotion_targets pt JOIN promotions p ON p.id=pt.promotion_id
        LEFT JOIN skus s ON s.id=pt.sku_id LEFT JOIN categories c ON c.id=pt.category_id
        WHERE (s.id IS NOT NULL AND s.store_id<>p.store_id) OR (c.id IS NOT NULL AND c.store_id<>p.store_id);
    IF violations>0 THEN RAISE EXCEPTION 'Promotion targets belong to another branch: %',violations; END IF;
    SELECT count(*) INTO violations FROM shelves a JOIN shelves b ON a.layout_id=b.layout_id AND a.id<b.id
        WHERE a.position_x<b.position_x+b.width AND a.position_x+a.width>b.position_x
          AND a.position_y<b.position_y+b.height AND a.position_y+a.height>b.position_y;
    IF violations>0 THEN RAISE EXCEPTION 'Overlapping shelves: %',violations; END IF;
    SELECT count(*) INTO violations FROM shelves sh JOIN store_layouts l ON l.id=sh.layout_id
        WHERE sh.position_x<0 OR sh.position_y<0 OR sh.width<=0 OR sh.height<=0 OR sh.position_x+sh.width>l.grid_width OR sh.position_y+sh.height>l.grid_height;
    IF violations>0 THEN RAISE EXCEPTION 'Shelves outside layout bounds: %',violations; END IF;
    SELECT count(*) INTO violations FROM skus s WHERE (SELECT count(*) FROM product_placements pp JOIN shelf_levels sl ON sl.id=pp.shelf_level_id
        JOIN shelves sh ON sh.id=sl.shelf_id JOIN store_layouts l ON l.id=sh.layout_id WHERE pp.sku_id=s.id AND pp.is_primary AND l.status='Active')<>1;
    IF violations>0 THEN RAISE EXCEPTION 'Each SKU must have exactly one primary active shelf location: %',violations; END IF;
    SELECT count(*) INTO violations FROM picking_order_items pi JOIN picking_orders po ON po.id=pi.picking_order_id JOIN skus s ON s.id=pi.sku_id
        LEFT JOIN product_placements pp ON pp.id=pi.placement_id WHERE po.store_id<>s.store_id OR (pi.placement_id IS NOT NULL AND (pp.id IS NULL OR pp.sku_id<>pi.sku_id));
    IF violations>0 THEN RAISE EXCEPTION 'Picking item/SKU/placement relationship mismatch: %',violations; END IF;
    SELECT count(*) INTO violations FROM roles r WHERE r.name='Cashier' AND r.store_id IS NULL AND
        (SELECT count(*) FROM role_permissions rp JOIN permissions p ON p.id=rp.permission_id WHERE rp.role_id=r.id
            AND p.code IN ('store_layouts:read','product_placements:read','picking_orders:read'))<>3;
    IF violations>0 THEN RAISE EXCEPTION 'Cashier Smart Store read permissions missing'; END IF;
    IF secret_value IS NOT NULL AND length(secret_value)>0 THEN
        FOR item IN SELECT * FROM employees WHERE username='owner' OR username='store_manager' OR username~'^manager0[2-5]$' OR username~'^cashier(0[1-9]|1[0-5])$' LOOP
            expected_password:=CASE WHEN item.username='owner' THEN 'Owner@123' WHEN item.username LIKE 'cashier%' THEN 'Cashier@123' ELSE 'Manager@123' END;
            expected_pin:=CASE WHEN item.username='owner' THEN '888888' WHEN item.username='store_manager' THEN '123456'
                WHEN item.username='cashier01' THEN '654321' WHEN item.username LIKE 'manager%' THEN (200000+right(item.username,2)::int)::text
                ELSE (300000+right(item.username,2)::int)::text END;
            IF crypt(expected_password,item.password_hash)<>item.password_hash OR crypt(expected_pin,item.pin_hash)<>item.pin_hash
                OR item.pin_lookup_hash<>encode(hmac(convert_to(expected_pin,'UTF8'),convert_to(secret_value,'UTF8'),'sha256'),'hex') THEN
                RAISE EXCEPTION 'Demo password/PIN/lookup hash mismatch for %. Use the correct API PIN lookup secret or a fresh demo DB.',item.username;
            END IF;
        END LOOP;
    END IF;
    RAISE NOTICE 'Demo verification passed: foreign keys, scope, payment totals, invoices, stock batches, placements and account hashes.';
END;
$verify$;

COMMIT;

-- Relationship / integrity smoke checks for all operational seed groups.
SELECT 'seed_orders' AS check_name, count(*) AS rows FROM orders WHERE created_at >= '2026-09-01+07' AND created_at < '2027-01-01+07'
UNION ALL SELECT 'seed_invoices', count(*) FROM invoices WHERE issued_at >= '2026-09-01+07' AND issued_at < '2027-01-01+07'
UNION ALL SELECT 'seed_payments', count(*) FROM payments WHERE paid_at >= '2026-09-01+07' AND paid_at < '2027-01-01+07'
UNION ALL SELECT 'seed_stock_receipts', count(*) FROM stock_in_vouchers WHERE created_at >= '2026-09-01+07' AND created_at < '2027-01-01+07'
UNION ALL SELECT 'seed_stock_transactions', count(*) FROM stock_transactions WHERE created_at >= '2026-09-01+07' AND created_at < '2027-01-01+07';

-- Per-store summary (accounts/categories/products/stock/sales/discounts/maps).
SELECT st.code,st.name,
    (SELECT count(*) FROM employees e WHERE e.store_id=st.id) employees,
    (SELECT count(*) FROM skus s WHERE s.store_id=st.id) skus,
    (SELECT count(*) FROM orders o WHERE o.store_id=st.id) orders,
    (SELECT count(*) FROM invoices i JOIN orders o ON o.id=i.order_id WHERE o.store_id=st.id) invoices,
    (SELECT count(*) FROM promotions p WHERE p.store_id=st.id) promotions,
    (SELECT count(*) FROM store_layouts l WHERE l.store_id=st.id) layouts,
    (SELECT count(*) FROM shelves sh JOIN store_layouts l ON l.id=sh.layout_id WHERE l.store_id=st.id) shelves,
    (SELECT count(*) FROM product_placements pp JOIN shelf_levels sl ON sl.id=pp.shelf_level_id
        JOIN shelves sh ON sh.id=sl.shelf_id JOIN store_layouts l ON l.id=sh.layout_id WHERE l.store_id=st.id AND l.status='Active') active_locations
FROM stores st WHERE code IN ('CH01','CH02','CH03','CH04','CH05') ORDER BY code;
