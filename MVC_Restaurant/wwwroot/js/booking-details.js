(() => {
    "use strict";

    const root = document.getElementById("bookingDetails");
    if (!root) return;

    const $ = id => document.getElementById(id);
    const nameInput = $("contactName");
    const phoneInput = $("contactPhone");
    const emailInput = $("contactEmail");
    const notesInput = $("specialRequests");
    const button = $("submitDetails");
    const errorBox = $("detailsError");

    let submitting = false;

    function showError(text) {
        errorBox.textContent = text;
        errorBox.hidden = false;
        errorBox.scrollIntoView({ behavior: "smooth", block: "nearest" });
    }

    function clearError() {
        errorBox.hidden = true;
        errorBox.textContent = "";
    }

    // Kiểm tra hình thức; API vẫn kiểm tra lại toàn bộ.
    function validate() {
        const name = nameInput.value.trim();
        const phone = phoneInput.value.replace(/[\s.\-]/g, "");
        const email = emailInput.value.trim();

        if (!name) return "Vui lòng nhập họ và tên.";
        if (!/^(0|\+84)\d{9}$/.test(phone))
            return "Số điện thoại không hợp lệ (ví dụ: 0901234567).";
        if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email))
            return "Email không hợp lệ.";

        return null;
    }

    function resetButton() {
        submitting = false;
        button.disabled = false;
        button.textContent = "Xác nhận & thanh toán cọc";
    }

    button.addEventListener("click", async () => {
        if (submitting) return;

        clearError();

        const problem = validate();
        if (problem) {
            showError(problem);
            return;
        }

        const token = root
            .querySelector('input[name="__RequestVerificationToken"]')?.value;

        submitting = true;
        button.disabled = true;
        button.textContent = "Đang tạo đặt bàn...";

        const payload = {
            reservationDate: root.dataset.date,
            dinnerSlotId: Number(root.dataset.slotId),
            guestCount: Number(root.dataset.guests),
            restaurantTableId: Number(root.dataset.tableId),
            specialRequests: notesInput.value.trim() || null,
            contactName: nameInput.value.trim(),
            contactPhone: phoneInput.value.replace(/[\s.\-]/g, ""),
            contactEmail: emailInput.value.trim()
        };

        try {
            const response = await fetch(root.dataset.createUrl, {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                    "Accept": "application/json",
                    "RequestVerificationToken": token || ""
                },
                body: JSON.stringify(payload)
            });

            let data = {};
            try { data = await response.json(); } catch { /* không phải JSON */ }

            if (response.ok && data.checkoutPath) {
                button.textContent = "Đang chuyển đến trang thanh toán...";
                window.location.assign(data.checkoutPath);
                return;
            }

            if (response.status === 401 || data.loginRequired) {
                window.location.href = root.dataset.loginUrl;
                return;
            }

            showError(data.message ||
                "Không thể tạo đặt bàn. Vui lòng thử lại.");

            if (response.status === 409) {
                showError((data.message || "Bàn không còn khả dụng.") +
                    " Vui lòng chọn lại bàn hoặc khung giờ khác.");
            }
        } catch {
            showError("Không thể kết nối đến máy chủ. Vui lòng thử lại.");
        }

        resetButton();
    });

    // Quay lại bằng nút Back (bfcache): mở khóa nút.
    window.addEventListener("pageshow", e => {
        if (e.persisted) resetButton();
    });
})();
