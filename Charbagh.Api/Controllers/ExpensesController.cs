using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Domain.Enums;
using System.Data;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class ExpensesController : ControllerBase
{
    private const long MaxReceiptBytes = 10 * 1024 * 1024;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public ExpensesController(
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpGet]
    [HasPermission("Expenses", PermissionAction.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] ExpenseCategory? category,
        [FromQuery] ExpenseStatus? status,
        CancellationToken cancellationToken)
    {
        if (!await HasBranchAccessAsync(cancellationToken))
            return Forbid();
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
            return BadRequest("تاریخ شروع نمی‌تواند بعد از تاریخ پایان باشد.");

        var query = _context.Expenses.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId);
        if (fromDate.HasValue)
            query = query.Where(x => x.ExpenseDate >= fromDate.Value.Date);
        if (toDate.HasValue)
            query = query.Where(x => x.ExpenseDate < toDate.Value.Date.AddDays(1));
        if (category.HasValue)
            query = query.Where(x => x.Category == category.Value);
        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);

        var rows = await query
            .OrderByDescending(x => x.ExpenseDate)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        return Ok(rows.Select(ToDto));
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Expenses", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!await HasBranchAccessAsync(cancellationToken))
            return Forbid();
        var expense = await _context.Expenses.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.BranchId == _currentBranch.BranchId, cancellationToken);
        return expense is null ? NotFound() : Ok(ToDto(expense));
    }

    [HttpPost]
    [HasPermission("Expenses", PermissionAction.Create)]
    [RequestSizeLimit(MaxReceiptBytes + 1024 * 1024)]
    public async Task<IActionResult> Create(
        [FromForm] CreateExpenseRequest request,
        CancellationToken cancellationToken)
    {
        if (!await HasBranchAccessAsync(cancellationToken))
            return Forbid();
        if (request.ExpenseDate == default)
            return BadRequest("تاریخ هزینه الزامی است.");

        string? savedKey = null;
        try
        {
            var expense = Expense.Create(
                _currentBranch.BranchId,
                request.Title,
                request.Category,
                request.Amount,
                request.ExpenseDate,
                _currentUser.UserId,
                request.Description);

            if (request.Receipt is not null)
            {
                var receipt = await SaveReceiptAsync(request.Receipt, cancellationToken);
                savedKey = receipt.StorageKey;
                expense.SetReceipt(receipt.StorageKey, receipt.OriginalName, receipt.ContentType, receipt.SizeBytes);
            }

            _context.Expenses.Add(expense);
            await _context.SaveChangesAsync(cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = expense.Id }, ToDto(expense));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            if (savedKey is not null)
                DeleteReceipt(savedKey);
            return BadRequest(ex.Message);
        }
        catch
        {
            if (savedKey is not null)
                DeleteReceipt(savedKey);
            throw;
        }
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Expenses", PermissionAction.Update)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateExpenseRequest request,
        CancellationToken cancellationToken)
    {
        if (!await HasBranchAccessAsync(cancellationToken))
            return Forbid();
        var expense = await _context.Expenses.FirstOrDefaultAsync(
            x => x.Id == id && x.BranchId == _currentBranch.BranchId, cancellationToken);
        if (expense is null)
            return NotFound();
        try
        {
            expense.UpdateDraft(request.Title, request.Category, request.Amount,
                request.ExpenseDate, request.Description);
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(ToDto(expense));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("{id:guid}/submit")]
    [HasPermission("Expenses", PermissionAction.Update)]
    public Task<IActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, x => x.Submit(), cancellationToken);

    [HttpPost("{id:guid}/approve")]
    [HasPermission("Expenses", PermissionAction.Approve)]
    public Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, x => x.Approve(_currentUser.UserId), cancellationToken);

    [HttpPost("{id:guid}/reject")]
    [HasPermission("Expenses", PermissionAction.Approve)]
    public async Task<IActionResult> Reject(
        Guid id,
        [FromBody] RejectExpenseRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest("دلیل رد هزینه الزامی است.");
        return await ChangeStatusAsync(id, x => x.Reject(request.Reason), cancellationToken);
    }

    [HttpPost("{id:guid}/mark-paid")]
    [HasPermission("Expenses", PermissionAction.Update)]
    public Task<IActionResult> MarkPaid(Guid id, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, x => x.MarkAsPaid(_currentUser.UserId), cancellationToken);

    [HttpPost("{id:guid}/cancel")]
    [HasPermission("Expenses", PermissionAction.Update)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken) =>
        ChangeStatusAsync(id, x => x.Cancel(), cancellationToken);

    [HttpGet("{id:guid}/receipt")]
    [HasPermission("Expenses", PermissionAction.View)]
    public async Task<IActionResult> DownloadReceipt(Guid id, CancellationToken cancellationToken)
    {
        if (!await HasBranchAccessAsync(cancellationToken))
            return Forbid();
        var expense = await _context.Expenses.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == id && x.BranchId == _currentBranch.BranchId, cancellationToken);
        if (expense?.ReceiptStorageKey is null)
            return NotFound();

        var path = Path.Combine(GetStoragePath(), expense.ReceiptStorageKey);
        if (!System.IO.File.Exists(path))
            return NotFound();
        return PhysicalFile(path, expense.ReceiptContentType ?? "application/octet-stream",
            expense.ReceiptOriginalName ?? "expense-receipt");
    }

    private async Task<IActionResult> ChangeStatusAsync(
        Guid id,
        Action<Expense> change,
        CancellationToken cancellationToken)
    {
        if (!await HasBranchAccessAsync(cancellationToken))
            return Forbid();
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var expense = await _context.Expenses.FirstOrDefaultAsync(
            x => x.Id == id && x.BranchId == _currentBranch.BranchId, cancellationToken);
        if (expense is null)
            return NotFound();
        try
        {
            change(expense);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(ToDto(expense));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return Conflict(ex.Message);
        }
    }

    private Task<bool> HasBranchAccessAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || _currentUser.UserId == Guid.Empty)
            return Task.FromResult(false);
        return _context.UserBranches.AnyAsync(x =>
            x.UserId == _currentUser.UserId &&
            x.BranchId == _currentBranch.BranchId &&
            x.IsActive &&
            x.Branch.IsActive, cancellationToken);
    }

    private async Task<ReceiptInfo> SaveReceiptAsync(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length <= 0 || file.Length > MaxReceiptBytes)
            throw new ArgumentException("حجم رسید باید حداکثر ۱۰ مگابایت باشد.");
        var extension = Path.GetExtension(Path.GetFileName(file.FileName)).ToLowerInvariant();
        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            _ => throw new ArgumentException("فرمت رسید فقط می‌تواند PDF، JPG یا PNG باشد.")
        };

        await using var stream = file.OpenReadStream();
        var header = new byte[8];
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        stream.Position = 0;
        var valid = extension switch
        {
            ".pdf" => read >= 5 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46 && header[4] == 0x2D,
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 8 && header.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            _ => false
        };
        if (!valid)
            throw new ArgumentException("محتوای فایل با پسوند آن مطابقت ندارد.");

        var key = $"{Guid.NewGuid():N}{extension}";
        var directory = GetStoragePath();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, key);
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await stream.CopyToAsync(output, cancellationToken);

        var originalName = Path.GetFileName(file.FileName);
        if (originalName.Length > 255)
            originalName = originalName[^255..];
        return new ReceiptInfo(key, originalName, contentType, file.Length);
    }

    private string GetStoragePath()
    {
        var configured = _configuration["Storage:ExpensesPath"];
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(_environment.ContentRootPath, "App_Data", "expenses")
            : Path.GetFullPath(configured);
    }

    private void DeleteReceipt(string key)
    {
        var path = Path.Combine(GetStoragePath(), key);
        if (System.IO.File.Exists(path))
            System.IO.File.Delete(path);
    }

    private static object ToDto(Expense x) => new
    {
        x.Id,
        x.BranchId,
        x.Title,
        category = (int)x.Category,
        categoryName = x.Category.ToString(),
        x.Amount,
        x.ExpenseDate,
        x.Description,
        status = (int)x.Status,
        statusName = x.Status.ToString(),
        x.ReceiptOriginalName,
        x.ReceiptContentType,
        x.ReceiptSizeBytes,
        x.CreatedByUserId,
        x.CreatedAt,
        x.SubmittedAt,
        x.ApprovedByUserId,
        x.ApprovedAt,
        x.RejectionReason,
        x.PaidByUserId,
        x.PaidAt
    };

    private sealed record ReceiptInfo(string StorageKey, string OriginalName, string ContentType, long SizeBytes);
}

public sealed class CreateExpenseRequest
{
    public string Title { get; set; } = string.Empty;
    public ExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }
    public DateTime ExpenseDate { get; set; }
    public string? Description { get; set; }
    public IFormFile? Receipt { get; set; }
}

public sealed class UpdateExpenseRequest
{
    public string Title { get; set; } = string.Empty;
    public ExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }
    public DateTime ExpenseDate { get; set; }
    public string? Description { get; set; }
}

public sealed record RejectExpenseRequest(string Reason);
