using Microsoft.EntityFrameworkCore;
using ContosoInventory.Server.Data;
using ContosoInventory.Server.Models;
using ContosoInventory.Shared.DTOs;

namespace ContosoInventory.Server.Services;

/// <summary>
/// Provides operations for managing inventory products.
/// </summary>
public class ProductService : IProductService
{
    private readonly InventoryContext _context;
    private readonly ILogger<ProductService> _logger;

    public ProductService(InventoryContext context, ILogger<ProductService> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<List<ProductResponseDto>> GetAllProductsAsync(int? categoryId)
    {
        try
        {
            if (categoryId.HasValue && categoryId.Value <= 0)
            {
                throw new ArgumentException("CategoryId must be greater than zero when provided.", nameof(categoryId));
            }

            IQueryable<Product> query = _context.Products.AsNoTracking();

            if (categoryId.HasValue)
            {
                query = query.Where(p => p.CategoryId == categoryId.Value);
            }

            var products = await query
                .OrderBy(p => p.Name)
                .ThenBy(p => p.Sku)
                .ToListAsync();

            return products.Select(MapToDto).ToList();
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving products.");
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<ProductResponseDto?> GetProductByIdAsync(int id)
    {
        try
        {
            if (id <= 0)
            {
                throw new ArgumentException("Product id must be greater than zero.", nameof(id));
            }

            var product = await _context.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == id);

            return product == null ? null : MapToDto(product);
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving product with ID {ProductId}.", id);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<ProductResponseDto> CreateProductAsync(CreateProductDto dto)
    {
        try
        {
            ValidateCreateDto(dto);

            var normalizedSku = dto.Sku.Trim();
            var skuExists = await _context.Products
                .AsNoTracking()
                .AnyAsync(p => EF.Functions.Collate(p.Sku, "NOCASE") == normalizedSku);

            if (skuExists)
            {
                throw new InvalidOperationException($"A product with SKU '{normalizedSku}' already exists.");
            }

            var categoryExists = await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId);
            if (!categoryExists)
            {
                throw new InvalidOperationException($"Category with ID '{dto.CategoryId}' does not exist.");
            }

            var product = new Product
            {
                Name = dto.Name.Trim(),
                Sku = dto.Sku.Trim(),
                Description = dto.Description.Trim(),
                Price = dto.Price,
                StockQuantity = dto.StockQuantity,
                CategoryId = dto.CategoryId,
                CreatedDate = DateTime.UtcNow,
                LastUpdatedDate = DateTime.UtcNow
            };

            _context.Products.Add(product);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database update error while creating product (SKU: {Sku}).", product.Sku);
                throw new InvalidOperationException("Unable to create product. Ensure SKU is unique and all fields meet validation requirements.", ex);
            }

            _logger.LogInformation("Product created: {ProductName} (ID: {ProductId}, SKU: {Sku}).", product.Name, product.Id, product.Sku);

            return MapToDto(product);
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating product '{ProductName}'.", dto?.Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<ProductResponseDto?> UpdateProductAsync(int id, UpdateProductDto dto)
    {
        try
        {
            if (id <= 0)
            {
                throw new ArgumentException("Product id must be greater than zero.", nameof(id));
            }

            ValidateUpdateDto(dto);

            var normalizedSku = dto.Sku.Trim();

            var product = await _context.Products.FindAsync(id);
            if (product == null)
            {
                return null;
            }

            var skuExists = await _context.Products
                .AsNoTracking()
                .AnyAsync(p => p.Id != id && EF.Functions.Collate(p.Sku, "NOCASE") == normalizedSku);

            if (skuExists)
            {
                throw new InvalidOperationException($"A product with SKU '{normalizedSku}' already exists.");
            }

            var categoryExists = await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId);
            if (!categoryExists)
            {
                throw new InvalidOperationException($"Category with ID '{dto.CategoryId}' does not exist.");
            }

            product.Name = dto.Name.Trim();
            product.Sku = normalizedSku;
            product.Description = dto.Description.Trim();
            product.Price = dto.Price;
            product.StockQuantity = dto.StockQuantity;
            product.CategoryId = dto.CategoryId;
            product.LastUpdatedDate = DateTime.UtcNow;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database update error while updating product with ID {ProductId} (SKU: {Sku}).", id, product.Sku);
                throw new InvalidOperationException("Unable to update product. Ensure SKU is unique and all fields meet validation requirements.", ex);
            }

            _logger.LogInformation("Product updated: {ProductName} (ID: {ProductId}, SKU: {Sku}).", product.Name, product.Id, product.Sku);

            return MapToDto(product);
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating product with ID {ProductId}.", id);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteProductAsync(int id)
    {
        try
        {
            if (id <= 0)
            {
                throw new ArgumentException("Product id must be greater than zero.", nameof(id));
            }

            var product = await _context.Products.FindAsync(id);
            if (product == null)
            {
                return false;
            }

            _context.Products.Remove(product);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Product deleted: {ProductName} (ID: {ProductId}, SKU: {Sku}).", product.Name, product.Id, product.Sku);

            return true;
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting product with ID {ProductId}.", id);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<ProductResponseDto?> RestockProductAsync(int id, RestockProductDto dto)
    {
        try
        {
            if (id <= 0)
            {
                throw new ArgumentException("Product id must be greater than zero.", nameof(id));
            }

            ValidateRestockDto(dto);

            var product = await _context.Products.FindAsync(id);
            if (product == null)
            {
                return null;
            }

            checked
            {
                product.StockQuantity += dto.Quantity;
            }

            product.LastUpdatedDate = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            _logger.LogInformation("Product restocked: ID {ProductId} increased by {Quantity}. New stock: {StockQuantity}.",
                product.Id, dto.Quantity, product.StockQuantity);

            return MapToDto(product);
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (OverflowException ex)
        {
            _logger.LogError(ex, "Stock quantity overflow for product with ID {ProductId} during restock.", id);
            throw new InvalidOperationException("Stock quantity exceeded the allowed limit.", ex);
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restocking product with ID {ProductId}.", id);
            throw;
        }
    }

    private static void ValidateCreateDto(CreateProductDto dto)
    {
        if (dto == null)
        {
            throw new ArgumentException("Product data is required.", nameof(dto));
        }

        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            throw new ArgumentException("Product name is required.", nameof(dto));
        }

        if (string.IsNullOrWhiteSpace(dto.Sku))
        {
            throw new ArgumentException("SKU is required.", nameof(dto));
        }

        if (string.IsNullOrWhiteSpace(dto.Description))
        {
            throw new ArgumentException("Description is required.", nameof(dto));
        }

        var normalizedName = dto.Name.Trim();
        if (normalizedName.Length > 100)
        {
            throw new ArgumentException("Product name cannot exceed 100 characters.", nameof(dto));
        }

        var normalizedSku = dto.Sku.Trim();
        if (normalizedSku.Length > 50)
        {
            throw new ArgumentException("SKU cannot exceed 50 characters.", nameof(dto));
        }

        var normalizedDescription = dto.Description.Trim();
        if (normalizedDescription.Length > 1000)
        {
            throw new ArgumentException("Description cannot exceed 1000 characters.", nameof(dto));
        }

        if (dto.Price <= 0)
        {
            throw new ArgumentException("Price must be greater than zero.", nameof(dto));
        }

        if (dto.StockQuantity < 0)
        {
            throw new ArgumentException("StockQuantity cannot be negative.", nameof(dto));
        }

        if (dto.CategoryId <= 0)
        {
            throw new ArgumentException("CategoryId must be greater than zero.", nameof(dto));
        }
    }

    private static void ValidateUpdateDto(UpdateProductDto dto)
    {
        if (dto == null)
        {
            throw new ArgumentException("Product data is required.", nameof(dto));
        }

        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            throw new ArgumentException("Product name is required.", nameof(dto));
        }

        if (string.IsNullOrWhiteSpace(dto.Sku))
        {
            throw new ArgumentException("SKU is required.", nameof(dto));
        }

        if (string.IsNullOrWhiteSpace(dto.Description))
        {
            throw new ArgumentException("Description is required.", nameof(dto));
        }

        var normalizedName = dto.Name.Trim();
        if (normalizedName.Length > 100)
        {
            throw new ArgumentException("Product name cannot exceed 100 characters.", nameof(dto));
        }

        var normalizedSku = dto.Sku.Trim();
        if (normalizedSku.Length > 50)
        {
            throw new ArgumentException("SKU cannot exceed 50 characters.", nameof(dto));
        }

        var normalizedDescription = dto.Description.Trim();
        if (normalizedDescription.Length > 1000)
        {
            throw new ArgumentException("Description cannot exceed 1000 characters.", nameof(dto));
        }

        if (dto.Price <= 0)
        {
            throw new ArgumentException("Price must be greater than zero.", nameof(dto));
        }

        if (dto.StockQuantity < 0)
        {
            throw new ArgumentException("StockQuantity cannot be negative.", nameof(dto));
        }

        if (dto.CategoryId <= 0)
        {
            throw new ArgumentException("CategoryId must be greater than zero.", nameof(dto));
        }
    }

    private static void ValidateRestockDto(RestockProductDto dto)
    {
        if (dto == null)
        {
            throw new ArgumentException("Restock data is required.", nameof(dto));
        }

        if (dto.Quantity <= 0)
        {
            throw new ArgumentException("Quantity must be greater than zero.", nameof(dto));
        }
    }

    private static ProductResponseDto MapToDto(Product product)
    {
        return new ProductResponseDto
        {
            Id = product.Id,
            Name = product.Name,
            Sku = product.Sku,
            Description = product.Description,
            Price = product.Price,
            StockQuantity = product.StockQuantity,
            CategoryId = product.CategoryId,
            CreatedDate = product.CreatedDate,
            LastUpdatedDate = product.LastUpdatedDate
        };
    }
}
