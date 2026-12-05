using System.ComponentModel;
using Dottor.AspNetCore.Components.WebMCP;

namespace WebMcp.Samples;

[WebMcpJsonContext(typeof(SampleJsonContext))]
public partial class Catalog
{
    private const string RemoveSchema = """{"type":"object","properties":{"ProductId":{"type":"integer"}},"required":["ProductId"]}""";
    private static readonly Product[] Products =
    [
        new(1, "Field notebook", "Stationery", 8.50m),
        new(2, "Desk lamp", "Lighting", 48m),
        new(3, "Grid planner", "Stationery", 18m)
    ];

    private Product[] visible = Products;
    private readonly Dictionary<int, int> cart = [];

    [WebMcpToolAttribute]
    [Description("Searches and updates the visible catalog using a query and optional category.")]
    private Product[] SearchProducts(SearchRequest request, int limit = 10) =>
        visible = Products.Where(product => product.Name.Contains(request.Query, StringComparison.OrdinalIgnoreCase) &&
            (request.Category is null || product.Category.Equals(request.Category, StringComparison.OrdinalIgnoreCase)))
            .Take(Math.Clamp(limit, 0, Products.Length)).ToArray();

    [WebMcpToolAttribute]
    [Description("Filters the visible catalog by category.")]
    private Product[] FilterProducts(string category) => SearchProducts(new("", category));

    [WebMcpToolAttribute(ReadOnlyHint = true)]
    [Description("Gets details for a product by ID.")]
    private Product? GetProductDetails(int productId) => Array.Find(Products, product => product.Id == productId);

    [WebMcpToolAttribute]
    [Description("Sorts the visible catalog by price.")]
    private Product[] SortProducts(bool descending = false) => visible =
        (descending ? visible.OrderByDescending(product => product.Price) : visible.OrderBy(product => product.Price)).ToArray();

    [WebMcpToolAttribute]
    [Description("Adds one product to the shopping cart.")]
    private CartSummary AddProduct(int productId) => ChangeQuantity(productId, cart.GetValueOrDefault(productId) + 1);

    [WebMcpToolAttribute]
    [Description("Changes a cart item's quantity, between zero and 99.")]
    private CartSummary ChangeQuantity(int productId, int quantity)
    {
        if (GetProductDetails(productId) is null || quantity is < 0 or > 99)
            throw new WebMcpInputException();

        if (quantity == 0)
            cart.Remove(productId);
        else
            cart[productId] = quantity;
        return Summary();
    }

    [WebMcpToolAttribute("get_cart_summary", ReadOnlyHint = true)]
    [Description("Returns the number of items and total price.")]
    private CartSummary Summary() =>
        new(cart.Values.Sum(), cart.Sum(item => GetProductDetails(item.Key)!.Price * item.Value));

    private ValueTask<CartSummary> RemoveProduct(CartChange change, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult(ChangeQuantity(change.ProductId, 0));
    }

    private void OnCartChanged() { }
}
