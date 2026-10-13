(() => {
    "use strict";

    const root = document.getElementById("paymentResult");
    if (!root || !root.dataset.statusUrl) return;

    const title = document.getElementById("resultTitle");
    const text = document.getElementById("resultText");
    const icon = document.getElementById("resultIcon");
    const box = document.getElementById("resultBox");

    // Chỉ dựa vào trạng thái do API trả về (đã cập nhật bởi webhook PayOS).
    const VIEWS = {
        Succeeded: {
            css: "is-success", icon: "✓",
            title: "Đặt cọc thành công",
            text: "Đặt bàn của bạn đã được xác nhận. Hẹn gặp bạn tại TRÈS BOND."
        },
        Pending: {
            css: "is-pending", icon: "…",
            title: "Đang chờ PayOS xác nhận",
            text: "Hệ thống đang chờ xác nhận thanh toán. Trang sẽ tự cập nhật, bạn không cần tải lại."
        },
        Failed: {
            css: "is-error", icon: "×",
            title: "Thanh toán chưa thành công",
            text: "Giao dịch đặt cọc không thành công hoặc đã hết hạn. Nếu tiền đã bị trừ, vui lòng liên hệ nhà hàng để được đối soát."
        }
    };

    function render(status) {
        const view = VIEWS[status] || VIEWS.Pending;
        box.classList.remove("is-success", "is-pending", "is-error");
        box.classList.add(view.css);
        icon.textContent = view.icon;
        title.textContent = view.title;
        text.textContent = view.text;
    }

    render(root.dataset.status);

    if (root.dataset.status !== "Pending") return;

    let attempts = 0;
    const MAX_ATTEMPTS = 40; // ~2 phút

    const timer = window.setInterval(async () => {
        attempts++;

        try {
            const response = await fetch(root.dataset.statusUrl, {
                headers: { Accept: "application/json" },
                credentials: "same-origin"
            });

            if (response.ok) {
                const data = await response.json();
                render(data.status);

                if (data.status && data.status !== "Pending") {
                    window.clearInterval(timer);
                    return;
                }
            }
        } catch {
            /* thử lại ở lần sau */
        }

        if (attempts >= MAX_ATTEMPTS) {
            window.clearInterval(timer);
            text.textContent =
                "Chưa nhận được xác nhận từ PayOS. Vui lòng kiểm tra lại " +
                "trong mục Đặt bàn của tôi sau ít phút.";
        }
    }, 3000);
})();
