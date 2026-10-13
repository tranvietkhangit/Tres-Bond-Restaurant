(() => {
    "use strict";

    const root = document.getElementById("checkoutPage");
    if (!root) return;

    const countdownEl = document.getElementById("countdown");
    const qrBox = document.getElementById("qrBox");
    const statusEl = document.getElementById("payStatus");
    const qrCard = document.getElementById("qrCard");
    const summaryCard = document.getElementById("summaryCard");
    const expiredBox = document.getElementById("expiredBox");
    const expiredTitle = document.getElementById("expiredTitle");
    const expiredText = document.getElementById("expiredText");

    const POLL_MS = 3000;

    // Thời điểm hết hạn tính từ số giây còn lại do server trả về
    // (tránh lệch đồng hồ giữa máy khách và máy chủ).
    let deadline = Date.now() + (Number(root.dataset.remaining) || 0) * 1000;
    let finished = false;
    let pollTimer = null;
    let tickTimer = null;

    /* ---------- Vẽ mã QR từ chuỗi VietQR của PayOS ---------- */
    function renderQr() {
        const text = root.dataset.qr;

        if (!text) {
            qrBox.innerHTML =
                '<p class="pay-qr-fallback">Không lấy được mã QR. ' +
                'Vui lòng dùng nút "Mở trang thanh toán PayOS" bên dưới.</p>';
            return;
        }

        if (typeof QRCode === "undefined") {
            qrBox.innerHTML =
                '<p class="pay-qr-fallback">Không tải được thư viện vẽ mã QR. ' +
                'Vui lòng dùng nút "Mở trang thanh toán PayOS" bên dưới.</p>';
            return;
        }

        try {
            new QRCode(qrBox, {
                text,
                width: 256,
                height: 256,
                colorDark: "#000000",
                colorLight: "#ffffff",
                correctLevel: QRCode.CorrectLevel.M
            });
        } catch {
            qrBox.innerHTML =
                '<p class="pay-qr-fallback">Không thể vẽ mã QR. ' +
                'Vui lòng dùng nút "Mở trang thanh toán PayOS" bên dưới.</p>';
        }
    }

    /* ---------- Đếm ngược ---------- */
    function formatTime(totalSeconds) {
        const m = Math.floor(totalSeconds / 60);
        const s = totalSeconds % 60;
        return `${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`;
    }

    function tick() {
        if (finished) return;

        const left = Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
        countdownEl.textContent = formatTime(left);
        countdownEl.classList.toggle("is-low", left <= 60);

        if (left <= 0) {
            // Hỏi server lần cuối: có thể khách vừa trả đúng lúc hết giờ.
            checkStatus(true);
        }
    }

    /* ---------- Kết thúc ---------- */
    function stopTimers() {
        finished = true;
        window.clearInterval(pollTimer);
        window.clearInterval(tickTimer);
    }

    function showExpired(title, text) {
        stopTimers();
        qrCard.hidden = true;
        summaryCard.hidden = true;
        expiredTitle.textContent = title;
        if (text) expiredText.textContent = text;
        expiredBox.hidden = false;
    }

    function showSuccess(url) {
        stopTimers();
        statusEl.textContent = "Đã nhận được tiền cọc. Đang chuyển trang...";
        statusEl.className = "pay-status is-success";
        window.location.replace(url || root.dataset.successUrl);
    }

    /* ---------- Hỏi trạng thái từ server ---------- */
    let checking = false;

    async function checkStatus(isFinalCheck) {
        if (finished || checking) return;
        checking = true;

        try {
            const response = await fetch(root.dataset.statusUrl, {
                headers: { Accept: "application/json" },
                credentials: "same-origin",
                cache: "no-store"
            });

            if (response.status === 401) {
                window.location.reload(); // sẽ được chuyển tới trang đăng nhập
                return;
            }

            if (!response.ok) return;

            const data = await response.json();

            if (data.status === "Succeeded") {
                showSuccess(data.successUrl);
                return;
            }

            if (data.status === "Failed" ||
                data.reservationStatus === "Cancelled") {
                showExpired("Thanh toán chưa thành công",
                    "Giao dịch đặt cọc không thành công hoặc đã bị hủy. " +
                    "Nếu tiền đã bị trừ, vui lòng liên hệ nhà hàng để được đối soát.");
                return;
            }

            if (data.canPay && Number.isFinite(data.remainingSeconds)) {
                // Đồng bộ lại đồng hồ theo server.
                deadline = Date.now() + data.remainingSeconds * 1000;
            } else if (isFinalCheck || !data.canPay) {
                showExpired("Đã hết thời gian thanh toán");
            }
        } catch {
            /* mất mạng tạm thời: thử lại ở lần sau */
        } finally {
            checking = false;
        }
    }

    renderQr();
    tick();
    tickTimer = window.setInterval(tick, 1000);
    pollTimer = window.setInterval(() => checkStatus(false), POLL_MS);
    checkStatus(false);

    // Quay lại tab sau khi chuyển sang app ngân hàng: kiểm tra ngay.
    document.addEventListener("visibilitychange", () => {
        if (!document.hidden) checkStatus(false);
    });
})();
