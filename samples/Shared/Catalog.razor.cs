using System.ComponentModel;
using Dottor.AspNetCore.Components.WebMCP;

namespace WebMcp.Samples;

[WebMcpJsonContext(typeof(SampleJsonContext))]
public partial class Catalog
{
    private static readonly Product[] Products =
    [
        new(1, "Field notebook", "Stationery", 8.50m),
        new(2, "Desk lamp", "Lighting", 48m),
        new(3, "Grid planner", "Stationery", 18m)
    ];

    private Product[] visible = Products;
    private readonly Dictionary<int, int> cart = [];

    private Product[] SearchProducts(SearchRequest request)
    {
        if (request.Query is null)
            throw new WebMcpInputException();

        return visible = Products.Where(product => product.Name.Contains(request.Query, StringComparison.OrdinalIgnoreCase) &&
            (request.Category is null || product.Category.Equals(request.Category, StringComparison.OrdinalIgnoreCase)))
            .Take(Math.Clamp(request.Limit, 0, Products.Length)).ToArray();
    }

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

    private bool CanCheckout => cart.Count > 0;

    [WebMcpTool(EnabledWhen = nameof(CanCheckout))]
    [Description("Removes an item from the cart.")]
    private CartSummary RemoveProduct(int productId) => ChangeQuantity(productId, 0);

    [WebMcpTool(EnabledWhen = nameof(CanCheckout))]
    [Description("Completes checkout in the sample and clears the cart.")]
    private CartSummary Checkout()
    {
        if (!CanCheckout)
            throw new WebMcpInputException();

        var summary = Summary();
        cart.Clear();
        return summary;
    }
}
