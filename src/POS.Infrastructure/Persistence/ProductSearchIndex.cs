namespace POS.Infrastructure.Persistence;

// Immutable PostgreSQL expression: no extension or custom dictionary required.
internal static class ProductSearchIndex
{
    internal const string VectorSql = """
        to_tsvector('simple'::regconfig,
            regexp_replace(
                translate(lower(coalesce(name, '') || ' ' || coalesce(brand, '')),
                    'àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ',
                    'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd'),
                '(?<=[[:alpha:]])(?=[[:digit:]])|(?<=[[:digit:]])(?=[[:alpha:]])', ' ', 'g'))
        """;
}
