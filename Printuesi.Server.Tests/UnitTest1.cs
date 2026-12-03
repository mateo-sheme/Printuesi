using Printuesi.Server.Services;
//purpose of this test is to test if a product code such as STK 30 which is MINI and it actually returns that
namespace Printuesi.Server.Tests
{
    public class ProductSizeResolverTests
    {
        private readonly Dictionary<string, string[]> _sizes = new()
        {
            ["Mini"] = new[] { "STK30", "BAJ30" },
            ["Normale"] = new[] { "BAJ18" },
            ["Rrethi"] = new[] { "RRETHI" }
        };

        [Theory]
        [InlineData("STK30", "Mini")]
        [InlineData("BAJ18", "Normale")]
        [InlineData("RRETHI", "Rrethi")]
        [InlineData("stk30", "Mini")] // Test case insensitivity)]
        public void TestProductSizeResolution(string code, string expectedSize)
        {
            var result = ProductSizeResolver.Resolve(code, _sizes);
            Assert.Equal(expectedSize, result);
        }

        [Fact]
        public void UnkownProduct_ReturnsNull()
        {
            var result = ProductSizeResolver.Resolve("UNKNOWN", _sizes);
            Assert.Null(result);
        }
    }
}
