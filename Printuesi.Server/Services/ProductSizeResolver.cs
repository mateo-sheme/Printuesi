namespace Printuesi.Server.Services

    //purpose of this class is to search dictionary and if it return Mini it finds the product code under that size
// it also ignores uppercase or lowercasse differences so that we dont case sensitivity
{
    public class ProductSizeResolver
    {
        public static string? Resolve(string productCode, IReadOnlyDictionary<string, string[]> sizeMap)
        {
            if (string.IsNullOrWhiteSpace(productCode))
                return null;
            foreach (var size in sizeMap)
            {
                if (size.Value.Any(code => string.Equals(code,productCode.Trim(),StringComparison.OrdinalIgnoreCase)))
                {
                    return size.Key;
                    
                }
            }
            return null;
        }
    }
}
