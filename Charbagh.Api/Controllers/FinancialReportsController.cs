using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Enums;
using Charbagh.Domain.Entities.Finance;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[HasPermission("Reports", PermissionAction.View)]
[Route("api/[controller]")]
public sealed class FinancialReportsController : ControllerBase
{
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IStudentRepository _studentRepository;
    private readonly ITransactionRepository _transactionRepository;
    private readonly ICurrentBranch _currentBranch;
    private readonly ICurrentUser _currentUser;
    private readonly CharbaghDbContext _context;

    public FinancialReportsController(
        IInvoiceRepository invoiceRepository,
        IPaymentRepository paymentRepository,
        IStudentRepository studentRepository,
        ITransactionRepository transactionRepository,
        ICurrentBranch currentBranch,
        ICurrentUser currentUser,
        CharbaghDbContext context)
    {
        _invoiceRepository = invoiceRepository;
        _paymentRepository = paymentRepository;
        _studentRepository = studentRepository;
        _transactionRepository = transactionRepository;
        _currentBranch = currentBranch;
        _currentUser = currentUser;
        _context = context;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return BadRequest("ابتدا شعبه فعال را انتخاب کنید.");
        if (_currentUser.UserId == Guid.Empty || !await _context.UserBranches.AnyAsync(x =>
            x.UserId == _currentUser.UserId && x.BranchId == _currentBranch.BranchId &&
            x.IsActive && x.Branch.IsActive, cancellationToken))
            return Forbid();

        var start = (fromDate ?? DateTime.Today.AddDays(-29)).Date;
        var end = (toDate ?? DateTime.Today).Date;

        if (start > end)
            return BadRequest("تاریخ شروع نمی‌تواند بعد از تاریخ پایان باشد.");

        var endExclusive = end.AddDays(1);

        var allInvoices = await _invoiceRepository.GetAllAsync(cancellationToken);
        var allPayments = await _paymentRepository.GetAllAsync(cancellationToken);
        var students = await _studentRepository.GetAllAsync(cancellationToken);
        var transactions = await _transactionRepository.GetAllAsync(cancellationToken);
        var allBranchExpenses = await _context.Expenses.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId)
            .ToListAsync(cancellationToken);
        var expensePeriod = allBranchExpenses
            .Where(x => x.ExpenseDate >= start && x.ExpenseDate < endExclusive)
            .ToList();
        var confirmedExpenses = expensePeriod
            .Where(x => x.Status is ExpenseStatus.Approved or ExpenseStatus.Paid)
            .ToList();
        var paidExpensePeriod = allBranchExpenses
            .Where(x => x.Status == ExpenseStatus.Paid && x.PaidAt.HasValue &&
                        x.PaidAt.Value >= start && x.PaidAt.Value < endExclusive)
            .ToList();
        var pendingExpensePeriod = expensePeriod
            .Where(x => x.Status == ExpenseStatus.PendingApproval)
            .ToList();
        var expenseCategorySummary = confirmedExpenses
            .GroupBy(x => x.Category)
            .Select(group => new
            {
                category = (int)group.Key,
                categoryName = group.Key.ToString(),
                amount = group.Sum(x => x.Amount),
                count = group.Count()
            })
            .OrderByDescending(x => x.amount)
            .ToList();

        // Financial reports are always scoped to the currently selected branch.
        var branchStudentIds = students
            .Where(x => x.User.UserBranches.Any(ub =>
                ub.BranchId == _currentBranch.BranchId && ub.IsActive))
            .Select(x => x.Id)
            .ToHashSet();
        students = students.Where(x => branchStudentIds.Contains(x.Id)).ToList();
        allInvoices = allInvoices.Where(x => branchStudentIds.Contains(x.StudentId)).ToList();
        var studentNames = students.ToDictionary(x => x.Id, x => x.User.FullName);
        var invoiceStudentNames = allInvoices.ToDictionary(
            x => x.Id,
            x => studentNames.TryGetValue(x.StudentId, out var name) ? name : "هنرجوی نامشخص");
        var branchInvoiceIds = allInvoices.Select(x => x.Id).ToHashSet();
        allPayments = allPayments.Where(x => branchInvoiceIds.Contains(x.InvoiceId)).ToList();
        transactions = transactions
            .Where(x => branchInvoiceIds.Contains(x.Payment.InvoiceId))
            .ToList();

        var paymentMethodNames = allPayments
            .Where(x => x.PaymentMethod != null)
            .GroupBy(x => x.PaymentMethodId)
            .ToDictionary(x => x.Key, x => x.First().PaymentMethod.Name);

        var invoicePeriod = allInvoices
            .Where(x => x.InvoiceDate >= start && x.InvoiceDate < endExclusive)
            .ToList();

        var validInvoices = invoicePeriod
            .Where(x => x.Status != InvoiceStatus.Draft &&
                        x.Status != InvoiceStatus.Cancelled)
            .ToList();

        var paymentReceiptTransactions = transactions
            .Where(x => x.Type == TransactionType.PaymentReceived)
            .ToList();

        var paymentIdsWithReceiptTransactions = paymentReceiptTransactions
            .Select(x => x.PaymentId)
            .ToHashSet();

        var successfulReceiptAmountsByInvoice = paymentReceiptTransactions
            .Where(x => x.Status == TransactionStatus.Successful)
            .GroupBy(x => x.Payment.InvoiceId)
            .ToDictionary(group => group.Key, group => group.Sum(x => x.Amount));

        var successfulRefundAmountsByInvoice = transactions
            .Where(x => x.Type == TransactionType.Refund &&
                        x.Status == TransactionStatus.Successful)
            .GroupBy(x => x.Payment.InvoiceId)
            .ToDictionary(group => group.Key, group => group.Sum(x => x.Amount));

        // Payments created before receipt transactions existed are recognized as legacy
        // receipts only up to the amount actually reflected in the invoice balance.
        var legacyConfirmedPaymentIds = new HashSet<Guid>();
        foreach (var invoice in allInvoices)
        {
            var legacyCapacity = invoice.PaidAmount;
            if (successfulRefundAmountsByInvoice.TryGetValue(invoice.Id, out var refunded))
                legacyCapacity += refunded;
            if (successfulReceiptAmountsByInvoice.TryGetValue(invoice.Id, out var received))
                legacyCapacity -= received;

            var legacyPayments = allPayments
                .Where(x => x.InvoiceId == invoice.Id &&
                            !paymentIdsWithReceiptTransactions.Contains(x.Id))
                .OrderBy(x => x.CreatedAt)
                .ToList();

            foreach (var legacyPayment in legacyPayments)
            {
                if (legacyCapacity < legacyPayment.Amount)
                    break;

                legacyConfirmedPaymentIds.Add(legacyPayment.Id);
                legacyCapacity -= legacyPayment.Amount;
            }
        }

        var paymentPeriod = transactions
            .Where(x => x.Type == TransactionType.PaymentReceived &&
                        x.Status == TransactionStatus.Successful &&
                        x.TransactionDate >= start &&
                        x.TransactionDate < endExclusive)
            .Select(x => new
            {
                Id = x.Id,
                InvoiceId = x.Payment.InvoiceId,
                PaymentDate = x.TransactionDate,
                Amount = x.Amount,
                PaymentMethodId = x.Payment.PaymentMethodId,
                PaymentMethodName = paymentMethodNames.TryGetValue(x.Payment.PaymentMethodId, out var methodName)
                    ? methodName : "روش نامشخص",
                ReferenceNumber = x.ReferenceNumber ?? x.Payment.ReferenceNumber,
                Note = x.Description ?? x.Payment.Note
            })
            .Concat(allPayments
                .Where(x => legacyConfirmedPaymentIds.Contains(x.Id) &&
                            x.PaymentDate >= start &&
                            x.PaymentDate < endExclusive)
                .Select(x => new
                {
                    Id = x.Id,
                    InvoiceId = x.InvoiceId,
                    PaymentDate = x.PaymentDate,
                    Amount = x.Amount,
                    PaymentMethodId = x.PaymentMethodId,
                    PaymentMethodName = paymentMethodNames.TryGetValue(x.PaymentMethodId, out var methodName)
                        ? methodName : "روش نامشخص",
                    ReferenceNumber = x.ReferenceNumber,
                    Note = x.Note
                }))
            .OrderBy(x => x.PaymentDate)
            .ToList();

        var pendingReceiptPeriod = transactions
            .Where(x => x.Type == TransactionType.PaymentReceived &&
                        x.Status == TransactionStatus.Pending &&
                        x.TransactionDate >= start &&
                        x.TransactionDate < endExclusive)
            .Select(x => new
            {
                Id = x.Id,
                PaymentId = x.PaymentId,
                TransactionDate = x.TransactionDate,
                Amount = x.Amount,
                PaymentMethodName = paymentMethodNames.TryGetValue(
                    x.Payment.PaymentMethodId, out var methodName) ? methodName : "روش نامشخص",
                ReferenceNumber = x.ReferenceNumber ?? x.Payment.ReferenceNumber
            })
            .OrderBy(x => x.TransactionDate)
            .ToList();

        var rejectedReceiptPeriod = transactions
            .Where(x => x.Type == TransactionType.PaymentReceived &&
                        x.Status == TransactionStatus.Failed &&
                        x.TransactionDate >= start &&
                        x.TransactionDate < endExclusive)
            .Select(x => new
            {
                Id = x.Id,
                InvoiceId = x.Payment.InvoiceId,
                StudentName = invoiceStudentNames.TryGetValue(x.Payment.InvoiceId, out var studentName)
                    ? studentName : "هنرجوی نامشخص",
                TransactionDate = x.TransactionDate,
                Amount = x.Amount,
                PaymentMethodName = paymentMethodNames.TryGetValue(
                    x.Payment.PaymentMethodId, out var methodName) ? methodName : "روش نامشخص",
                ReferenceNumber = x.ReferenceNumber ?? x.Payment.ReferenceNumber,
                RejectionReason = x.Description
            })
            .OrderByDescending(x => x.TransactionDate)
            .ToList();

        var paymentMethodSummary = paymentPeriod
            .GroupBy(x => x.PaymentMethodName)
            .Select(group => new
            {
                paymentMethodName = group.Key,
                amount = group.Sum(x => x.Amount),
                count = group.Count()
            })
            .OrderByDescending(x => x.amount)
            .ToList();

        var refundPeriod = transactions
            .Where(x => x.Type == TransactionType.Refund &&
                        x.Status == TransactionStatus.Successful &&
                        x.TransactionDate >= start &&
                        x.TransactionDate < endExclusive)
            .OrderBy(x => x.TransactionDate)
            .ToList();

        var cashFlowEvents = paymentPeriod
            .Select(x => new { Date = x.PaymentDate.Date, Amount = x.Amount })
            .Concat(refundPeriod.Select(x => new
            {
                Date = x.TransactionDate.Date,
                Amount = -x.Amount
            }))
            .ToList();

        var dailyPayments = cashFlowEvents
            .GroupBy(x => x.Date)
            .OrderBy(x => x.Key)
            .Select(group => new
            {
                date = group.Key,
                amount = group.Sum(x => x.Amount),
                count = group.Count()
            })
            .ToList();

        var monthlyPayments = cashFlowEvents
            .GroupBy(x => new DateTime(x.Date.Year, x.Date.Month, 1))
            .OrderBy(x => x.Key)
            .Select(group => new
            {
                month = group.Key,
                amount = group.Sum(x => x.Amount),
                count = group.Count()
            })
            .ToList();

        // Compare invoiced/approved amounts (accrual view) separately from actual cash movements.
        var financialMonthKeys = validInvoices.Select(x => new DateTime(x.InvoiceDate.Year, x.InvoiceDate.Month, 1))
            .Concat(confirmedExpenses.Select(x => new DateTime(x.ExpenseDate.Year, x.ExpenseDate.Month, 1)))
            .Concat(paymentPeriod.Select(x => new DateTime(x.PaymentDate.Year, x.PaymentDate.Month, 1)))
            .Concat(refundPeriod.Select(x => new DateTime(x.TransactionDate.Year, x.TransactionDate.Month, 1)))
            .Concat(paidExpensePeriod.Where(x => x.PaidAt.HasValue)
                .Select(x => new DateTime(x.PaidAt!.Value.Year, x.PaidAt.Value.Month, 1)))
            .Distinct()
            .OrderBy(x => x)
            .ToList();

        var monthlyFinancials = financialMonthKeys.Select(month =>
        {
            var nextMonth = month.AddMonths(1);
            var invoiced = validInvoices.Where(x => x.InvoiceDate >= month && x.InvoiceDate < nextMonth)
                .Sum(x => x.TotalAmount);
            var approvedExpenses = confirmedExpenses.Where(x => x.ExpenseDate >= month && x.ExpenseDate < nextMonth)
                .Sum(x => x.Amount);
            var collected = paymentPeriod.Where(x => x.PaymentDate >= month && x.PaymentDate < nextMonth)
                .Sum(x => x.Amount);
            var refunds = refundPeriod.Where(x => x.TransactionDate >= month && x.TransactionDate < nextMonth)
                .Sum(x => x.Amount);
            var paidExpenses = paidExpensePeriod.Where(x => x.PaidAt.HasValue &&
                x.PaidAt.Value >= month && x.PaidAt.Value < nextMonth).Sum(x => x.Amount);

            return new
            {
                month,
                invoicedAmount = invoiced,
                approvedExpenseAmount = approvedExpenses,
                operatingBalance = invoiced - approvedExpenses,
                collectedAmount = collected - refunds,
                paidExpenseAmount = paidExpenses,
                netCashFlow = collected - refunds - paidExpenses
            };
        }).ToList();

        var serviceRevenue = validInvoices
            .SelectMany(invoice => invoice.Items.Select(item => new
            {
                serviceName = item.Description,
                netAmount = invoice.Subtotal > 0
                    ? item.TotalAmount - (item.TotalAmount / invoice.Subtotal * invoice.DiscountAmount)
                    : item.TotalAmount,
                quantity = item.Quantity
            }))
            .GroupBy(item => item.serviceName)
            .Select(group => new
            {
                serviceName = group.Key,
                amount = Math.Round(group.Sum(item => item.netAmount), 2),
                quantity = group.Sum(item => item.quantity)
            })
            .OrderByDescending(x => x.amount)
            .ToList();

        var outstandingInvoices = allInvoices
            .Where(x => x.Status == InvoiceStatus.Unpaid ||
                        x.Status == InvoiceStatus.PartiallyPaid)
            .Where(x => x.RemainingAmount > 0.01m)
            .OrderByDescending(x => x.InvoiceDate)
            .Select(x => new
            {
                invoiceId = x.Id,
                invoiceDate = x.InvoiceDate,
                studentId = x.StudentId,
                studentName = studentNames.TryGetValue(x.StudentId, out var name)
                    ? name
                    : "هنرجوی نامشخص",
                totalAmount = x.TotalAmount,
                paidAmount = x.PaidAmount,
                remainingAmount = x.RemainingAmount,
                status = x.Status
            })
            .ToList();

        var studentBalances = outstandingInvoices
            .GroupBy(x => new { x.studentId, x.studentName })
            .Select(group => new
            {
                studentId = group.Key.studentId,
                studentName = group.Key.studentName,
                invoiceCount = group.Count(),
                remainingAmount = group.Sum(x => x.remainingAmount)
            })
            .OrderByDescending(x => x.remainingAmount)
            .ToList();

        return Ok(new
        {
            fromDate = start,
            toDate = end,
            invoiceCount = validInvoices.Count,
            invoicedAmount = validInvoices.Sum(x => x.TotalAmount),
            discountAmount = validInvoices.Sum(x => x.DiscountAmount),
            operatingBalance = validInvoices.Sum(x => x.TotalAmount) -
                               confirmedExpenses.Sum(x => x.Amount),
            collectedAmount = paymentPeriod.Sum(x => x.Amount) -
                              refundPeriod.Sum(x => x.Amount),
            netCashFlow = paymentPeriod.Sum(x => x.Amount) -
                          refundPeriod.Sum(x => x.Amount) -
                          paidExpensePeriod.Sum(x => x.Amount),
            paymentCount = paymentPeriod.Count,
            refundAmount = refundPeriod.Sum(x => x.Amount),
            refundCount = refundPeriod.Count,
            outstandingAmount = outstandingInvoices.Sum(x => x.remainingAmount),
            outstandingInvoiceCount = outstandingInvoices.Count,
            approvedExpenseAmount = confirmedExpenses.Sum(x => x.Amount),
            approvedExpenseCount = confirmedExpenses.Count,
            paidExpenseAmount = paidExpensePeriod.Sum(x => x.Amount),
            paidExpenseCount = paidExpensePeriod.Count,
            pendingApprovalExpenseAmount = pendingExpensePeriod.Sum(x => x.Amount),
            pendingApprovalExpenseCount = pendingExpensePeriod.Count,
            expenseCategorySummary,
            expenses = expensePeriod.OrderByDescending(x => x.ExpenseDate).Select(x => new
            {
                id = x.Id,
                title = x.Title,
                category = (int)x.Category,
                categoryName = x.Category.ToString(),
                amount = x.Amount,
                expenseDate = x.ExpenseDate,
                status = (int)x.Status,
                statusName = x.Status.ToString(),
                paidAt = x.PaidAt,
                receiptOriginalName = x.ReceiptOriginalName
            }),
            pendingReceiptAmount = pendingReceiptPeriod.Sum(x => x.Amount),
            pendingReceiptCount = pendingReceiptPeriod.Count,
            pendingReceipts = pendingReceiptPeriod.Select(x => new
            {
                id = x.Id,
                paymentId = x.PaymentId,
                transactionDate = x.TransactionDate,
                amount = x.Amount,
                paymentMethodName = x.PaymentMethodName,
                referenceNumber = x.ReferenceNumber
            }),
            rejectedReceiptAmount = rejectedReceiptPeriod.Sum(x => x.Amount),
            rejectedReceiptCount = rejectedReceiptPeriod.Count,
            rejectedReceipts = rejectedReceiptPeriod.Select(x => new
            {
                id = x.Id,
                invoiceId = x.InvoiceId,
                studentName = x.StudentName,
                transactionDate = x.TransactionDate,
                amount = x.Amount,
                paymentMethodName = x.PaymentMethodName,
                referenceNumber = x.ReferenceNumber,
                rejectionReason = x.RejectionReason
            }),
            paymentMethodSummary,
            dailyPayments,
            monthlyPayments,
            monthlyFinancials,
            serviceRevenue,
            studentBalances,
            outstandingInvoices,
            payments = paymentPeriod.Select(x => new
            {
                id = x.Id,
                invoiceId = x.InvoiceId,
                paymentDate = x.PaymentDate,
                amount = x.Amount,
                paymentMethodId = x.PaymentMethodId,
                paymentMethodName = x.PaymentMethodName,
                referenceNumber = x.ReferenceNumber,
                note = x.Note
            }),
            refunds = refundPeriod.Select(x => new
            {
                id = x.Id,
                paymentId = x.PaymentId,
                transactionDate = x.TransactionDate,
                amount = x.Amount,
                referenceNumber = x.ReferenceNumber,
                description = x.Description
            })
        });
    }
}
