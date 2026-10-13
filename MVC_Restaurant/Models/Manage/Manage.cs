namespace MVC_Restaurant.Models.Manage
{
    public class ManageReservationRow
    {
        public int Id { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerEmail { get; set; }

        // Thông tin liên hệ khách nhập khi đặt bàn (có thể khác tài khoản).
        public string? ContactName { get; set; }
        public string? ContactPhone { get; set; }
        public string? ContactEmail { get; set; }

        public int? RestaurantTableId { get; set; }
        public DateTime ReservationDateTime { get; set; }
        public int GuestCount { get; set; }
        public string? DinnerSlotName { get; set; }
        public string? TableName { get; set; }
        public string? SpecialRequests { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class ManageTransactionRow
    {
        public int Id { get; set; }
        public int? InvoiceId { get; set; }
        public int? ReservationId { get; set; }
        public string TransactionType { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? ReferenceCode { get; set; }
        public long? PayOSOrderCode { get; set; }
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? CompletedAt { get; set; }

        // PayOS đã báo nhận tiền nhưng hệ thống chưa tự xác nhận
        // (giao dịch đến muộn/đặt bàn không còn Pending). Webhook ghi
        // dấu hiệu này vào Notes; chưa có cột riêng trong database.
        public bool NeedsReconciliation =>
            Notes != null &&
            Notes.Contains("đối soát", StringComparison.OrdinalIgnoreCase);
    }

    public class ReservationListViewModel
    {
        public List<ManageReservationRow> Items { get; set; } = new();
        public string? Status { get; set; }
        public string? Date { get; set; }
        public string? Query { get; set; }
        public string? Error { get; set; }

        // Phiên dùng bữa đang hoạt động theo mã đặt bàn (để kết thúc bữa ăn).
        public Dictionary<int, int> ActiveSessionByReservation { get; set; }
            = new();
    }

    public class TransactionListViewModel
    {
        public List<ManageTransactionRow> Items { get; set; } = new();
        public string? Status { get; set; }
        public string? Kind { get; set; }
        public int ReconciliationCount { get; set; }
        public string? Error { get; set; }
    }

    public class RevenueViewModel
    {
        public string? Error { get; set; }
        public string Period { get; set; } = "month";
        public decimal TotalRevenue { get; set; }
        public decimal DepositRevenue { get; set; }
        public decimal InvoiceRevenue { get; set; }
        public int SuccessfulTransactions { get; set; }
        public int PendingTransactions { get; set; }
        public List<RevenueDayRow> Days { get; set; } = new();
    }

    public class RevenueDayRow
    {
        public DateTime Day { get; set; }
        public decimal Amount { get; set; }
        public int Count { get; set; }
    }

    public class DashboardViewModel
    {
        public RevenueViewModel Revenue { get; set; } = new();
        public int TodayTotal { get; set; }
        public Dictionary<string, int> ReservationStatusCounts { get; set; } = new();
        public int TodayConfirmed { get; set; }
        public int TodayCheckedIn { get; set; }
        public int PendingDeposit { get; set; }
        public int PendingPayments { get; set; }
        public int ReconciliationCount { get; set; }
        public string? Error { get; set; }
    }

    public class ManageUserRow
    {
        public string Id { get; set; } = string.Empty;
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public bool EmailConfirmed { get; set; }
        public bool IsLockedOut { get; set; }
        public List<string> Roles { get; set; } = new();
    }

    public class ManageUsersPage
    {
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalUsers { get; set; }
        public int TotalPages { get; set; }
        public List<ManageUserRow> Users { get; set; } = new();
    }

    public class UsersViewModel
    {
        public ManageUsersPage Data { get; set; } = new();
        public string? Keyword { get; set; }
        public string? CurrentUserId { get; set; }
        public string? Error { get; set; }
    }

    // ---------- Bàn ăn và phiên dùng bữa ----------
    public class ManageTableRow
    {
        public int Id { get; set; }
        public string TableName { get; set; } = string.Empty;
        public int Capacity { get; set; }

        // Available / Reserved / Occupied: do API cập nhật theo
        // check-in, kết thúc bữa ăn và hủy đặt bàn.
        public string Status { get; set; } = "Available";
        public bool IsActive { get; set; } = true;
        public decimal PositionX { get; set; }
        public decimal PositionY { get; set; }
        public string Shape { get; set; } = "Rectangle";
        public int DisplaySize { get; set; } = 80;
        public decimal? DepositAmount { get; set; }
    }

    public class ManageSessionRow
    {
        public int Id { get; set; }
        public int? ReservationId { get; set; }
        public string? CustomerName { get; set; }
        public int RestaurantTableId { get; set; }
        public string? TableName { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    // API trả { message, data: [...] }.
    public class ApiListEnvelope<T>
    {
        public List<T> Data { get; set; } = new();
    }

    public class ReceptionDashboardViewModel
    {
        public List<ManageReservationRow> Today { get; set; } = new();
        public List<ManageSessionRow> ActiveSessions { get; set; } = new();
        public Dictionary<int, int> ActiveSessionByReservation { get; set; }
            = new();

        public int AwaitingDeposit { get; set; }
        public int AwaitingArrival { get; set; }
        public int CheckedIn { get; set; }

        // Tổng khách của các lượt còn hiệu lực trong ngày.
        public int ExpectedGuests { get; set; }

        public string? Error { get; set; }
    }

    public class ReceptionOrderItemRow
    {
        public int MenuId { get; set; }
        public string? MenuName { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Subtotal { get; set; }
    }
    public class ReceptionOrderRow
    {
        public int Id { get; set; }
        public string Status { get; set; } = "Pending";
        public decimal TotalAmount { get; set; }
        public List<ReceptionOrderItemRow> Items { get; set; } = new();
    }
    public class ReceptionOrderViewModel
    {
        public int SessionId { get; set; }
        public List<ManageMenuRow> Menus { get; set; } = new();
        public List<ReceptionOrderRow> Orders { get; set; } = new();
        public string? Error { get; set; }
    }

    public class ReceptionTablesViewModel
    {
        public List<ManageTableRow> Tables { get; set; } = new();
        public List<ManageSessionRow> ActiveSessions { get; set; } = new();
        public string? Error { get; set; }
    }

    public class TableAdminViewModel
    {
        public List<ManageTableRow> Tables { get; set; } = new();
        public string? Error { get; set; }
    }

    // ---------- Thực đơn ----------
    public class ManageCategoryRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
    }

    public class ManageMenuRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsAvailable { get; set; }
        public int CategoryId { get; set; }
        public ManageCategoryRow? Category { get; set; }
    }

    public class MenuListViewModel
    {
        public List<ManageMenuRow> Items { get; set; } = new();
        public List<ManageCategoryRow> Categories { get; set; } = new();
        public int? CategoryId { get; set; }
        public string? Keyword { get; set; }
        public string ApiBase { get; set; } = string.Empty;
        public string? Error { get; set; }
    }

    public class MenuFormViewModel
    {
        public int Id { get; set; }

        [System.ComponentModel.DataAnnotations.Required(
            ErrorMessage = "Vui lòng nhập tên món")]
        [System.ComponentModel.DataAnnotations.StringLength(150,
            ErrorMessage = "Tên món không được vượt quá 150 ký tự")]
        public string Name { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(1000,
            ErrorMessage = "Mô tả không được vượt quá 1000 ký tự")]
        public string? Description { get; set; }

        [System.ComponentModel.DataAnnotations.Range(
            typeof(decimal), "1", "100000000",
            ErrorMessage = "Giá món phải lớn hơn 0")]
        public decimal Price { get; set; }

        public bool IsAvailable { get; set; } = true;

        [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue,
            ErrorMessage = "Vui lòng chọn danh mục")]
        public int CategoryId { get; set; }

        // Chỉ để hiển thị ảnh hiện tại; ảnh mới gửi qua IFormFile.
        public string? ImageUrl { get; set; }

        // Chỉ để hiển thị: không đưa vào kiểm tra dữ liệu gửi lên.
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public List<ManageCategoryRow> Categories { get; set; } = new();

        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public string ApiBase { get; set; } = string.Empty;

        public string? Error { get; set; }
    }

    // ---------- Ngày nghỉ ----------
    public class ManageClosureRow
    {
        public int Id { get; set; }
        public DateOnly ClosureDate { get; set; }
        public string? Reason { get; set; }
    }

    public class ClosuresViewModel
    {
        public List<ManageClosureRow> Items { get; set; } = new();
        public string? Error { get; set; }
    }
}

namespace MVC_Restaurant.Models.Manage
{
    public class ReceptionCheckoutItem
    {
        public string Name { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Total { get; set; }
    }
    public class ReceptionCheckoutPreview
    {
        public int DiningSessionId { get; set; }
        public int? ReservationId { get; set; }
        public string Status { get; set; } = string.Empty;
        public List<ReceptionCheckoutItem> Items { get; set; } = new();
        public decimal Subtotal { get; set; }
        public decimal DepositApplied { get; set; }
        public decimal AmountDue { get; set; }
        public decimal UnusedDeposit { get; set; }
        public int UnfinishedOrders { get; set; }
        public System.Text.Json.JsonElement? Invoice { get; set; }
    }
}

namespace MVC_Restaurant.Models.Manage
{
    public class CustomerActiveSession
    {
        public int Id { get; set; }
        public int RestaurantTableId { get; set; }
        public string? TableName { get; set; }
        public DateTime StartedAt { get; set; }
        public string Status { get; set; } = "";
    }
    public class CustomerOrderViewModel
    {
        public int SessionId { get; set; }
        public List<CustomerActiveSession> Sessions { get; set; } = new();
        public List<ManageMenuRow> Menus { get; set; } = new();
        public List<ReceptionOrderRow> Orders { get; set; } = new();
        public string? Error { get; set; }
    }
}
