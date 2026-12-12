-- Read-only report. Resolve mismatches using verified documents/counts before enabling strict batch checks.
WITH batches AS (
    SELECT store_id, sku_id, SUM(qty) AS batch_qty
    FROM stock_batches GROUP BY store_id, sku_id
)
SELECT COALESCE(e.store_id,b.store_id) AS store_id,
       COALESCE(e.sku_id,b.sku_id) AS sku_id,
       e.qty_on_hand, COALESCE(b.batch_qty,0) AS batch_qty,
       e.qty_on_hand-COALESCE(b.batch_qty,0) AS difference
FROM stock_entries e FULL JOIN batches b ON b.store_id=e.store_id AND b.sku_id=e.sku_id
WHERE e.sku_id IS NULL OR e.qty_on_hand<>COALESCE(b.batch_qty,0)
ORDER BY 1,2;
