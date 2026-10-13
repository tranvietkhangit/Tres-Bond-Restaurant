
(() => {
    "use strict";

    const $ = id => document.getElementById(id);

    const dateInput = $("bookingDate");
    const slotInput = $("dinnerSlot");
    const guestsInput = $("guestCount");

    const summaryDate = $("summaryDate");
    const summarySlot = $("summarySlot");
    const summaryGuests = $("summaryGuests");
    const summaryTable = $("summaryTable");

    const message = $("selectionMessage");
    const continueButton = $("continueBooking");
    const page = $("bookingPage");
    const notesInput = $("specialRequests");

    const tables = [
        ...document.querySelectorAll(".floor-table")
    ];

    if (
        !dateInput ||
        !slotInput ||
        !guestsInput ||
        !message ||
        !continueButton
    ) {
        return;
    }

    let selectedTable = null;

    // Trạng thái khả dụng lấy từ API (chỉ để hiển thị;
    // API kiểm tra lại khi tạo đặt bàn).
    let bookedTableIds = new Set();
    let dayClosedReason = null;   // chuỗi khi nhà hàng nghỉ
    let slotIsPast = false;
    let availabilityLoaded = false;
    let availabilityError = false;
    let submitting = false;
    let availabilityRequestId = 0;

    const isAuthenticated = page?.dataset.authenticated === "true";
    const isCustomer = page?.dataset.customer === "true";

    function todayLocal() {
        const now = new Date();

        return [
            now.getFullYear(),
            String(now.getMonth() + 1).padStart(2, "0"),
            String(now.getDate()).padStart(2, "0")
        ].join("-");
    }

    dateInput.min = todayLocal();

    if (
        !dateInput.value ||
        dateInput.value < todayLocal()
    ) {
        dateInput.value = todayLocal();
    }

    /* =====================================
       GHẾ BÀN TRÒN
    ===================================== */

    function createCircleSeats(table, capacity) {

        for (let i = 0; i < capacity; i++) {

            const seat = document.createElement("span");

            seat.className = "table-seat";

            const angle = i * 360 / capacity;

            seat.style.setProperty(
                "--seat-angle",
                `${angle}deg`
            );

            seat.setAttribute("aria-hidden", "true");

            table.appendChild(seat);
        }
    }

    /* =====================================
       GHẾ BÀN CHỮ NHẬT
    ===================================== */

    function createRectangleSeats(table, capacity) {

        const size = Number.parseFloat(
            getComputedStyle(table)
                .getPropertyValue("--table-size")
        ) || 80;

        const height = size * 0.78;
        // Bàn cạnh sofa: sofa thay cho ghế ở phía trái.
        // Các ghế rời được vẽ bên phải bàn.
        if (["T08", "T09", "T10"].includes(
            table.dataset.tableName
        )) {
            for (let i = 0; i < 3; i++) {
                const seat = document.createElement("span");
                seat.className = "table-seat";

                seat.style.left = `${size + 10}px`;
                seat.style.top = `${height * (i + 1) / 4}px`;
                seat.style.transform = "translate(-50%, -50%)";
                seat.setAttribute("aria-hidden", "true");

                table.appendChild(seat);
            }

            return;
        }
        // Ghế chia đều trên hai cạnh dài.
        const topCount = Math.ceil(capacity / 2);
        const bottomCount = capacity - topCount;

        function addSeat(x, y) {

            const seat = document.createElement("span");

            seat.className = "table-seat";

            seat.style.left = `${x}px`;
            seat.style.top = `${y}px`;

            // Ghi đè phép quay dành cho bàn tròn.
            seat.style.transform =
                "translate(-50%, -50%)";

            seat.setAttribute("aria-hidden", "true");

            table.appendChild(seat);
        }

        for (let i = 0; i < topCount; i++) {

            const x = size *
                (i + 1) / (topCount + 1);

            addSeat(x, -9);
        }

        for (let i = 0; i < bottomCount; i++) {

            const x = size *
                (i + 1) / (bottomCount + 1);

            addSeat(x, height + 9);
        }
    }

    function renderSeats() {

        for (const table of tables) {

            table.querySelectorAll(".table-seat")
                .forEach(seat => seat.remove());

            const capacity = Math.max(
                0,
                Math.min(
                    6,
                    Number(table.dataset.capacity) || 0
                )
            );

            const isCircle =
                table.dataset.shape === "Circle";

            if (isCircle) {
                createCircleSeats(table, capacity);
            } else {
                createRectangleSeats(table, capacity);
            }
        }
    }

    /* =====================================
       CẬP NHẬT THÔNG TIN
    ===================================== */

    function refresh() {

        const guests = Number(guestsInput.value);

        if (summaryDate) {
            summaryDate.textContent = dateInput.value
                ? new Date(
                    `${dateInput.value}T12:00:00`
                ).toLocaleDateString("vi-VN")
                : "Chưa chọn";
        }

        if (summarySlot) {
            summarySlot.textContent =
                slotInput.selectedOptions[0]
                    ?.textContent.trim() || "Chưa chọn";
        }

        if (summaryGuests) {
            summaryGuests.textContent =
                `${guests} người`;
        }

        for (const table of tables) {

            const capacity =
                Number(table.dataset.capacity);

            const unsuitable = capacity < guests;

            const booked = bookedTableIds.has(
                Number(table.dataset.tableId)
            );

            const blocked =
                !availabilityLoaded ||
                dayClosedReason !== null ||
                slotIsPast;

            table.disabled = unsuitable || booked || blocked;

            table.classList.toggle(
                "is-unsuitable",
                unsuitable
            );

            table.classList.toggle("is-booked", booked);

            if (
                selectedTable === table &&
                (unsuitable || booked || blocked)
            ) {
                selectedTable = null;
            }
        }

        for (const table of tables) {

            const active = table === selectedTable;

            table.classList.toggle(
                "is-selected",
                active
            );

            table.setAttribute(
                "aria-pressed",
                String(active)
            );
        }

        if (summaryTable) {
            summaryTable.textContent =
                selectedTable?.dataset.tableName ||
                "Chưa chọn";
        }

        const valid =
            Boolean(selectedTable) &&
            Boolean(dateInput.value) &&
            dateInput.value >= todayLocal() &&
            availabilityLoaded &&
            dayClosedReason === null &&
            !slotIsPast &&
            !submitting;

        continueButton.disabled = !valid;
        message.classList.remove("is-error");

        if (availabilityError) {

            message.textContent =
                "Không tải được tình trạng bàn. Vui lòng thử lại.";
            message.classList.add("is-error");

        } else if (dayClosedReason !== null) {

            message.textContent = dayClosedReason
                ? `Nhà hàng nghỉ vào ngày này (${dayClosedReason}).`
                : "Nhà hàng nghỉ vào ngày này.";
            message.classList.add("is-error");

        } else if (slotIsPast) {

            message.textContent =
                "Khung giờ này đã qua, vui lòng chọn khung giờ khác.";
            message.classList.add("is-error");

        } else if (!availabilityLoaded) {

            message.textContent =
                "Đang kiểm tra tình trạng bàn...";

        } else if (!dateInput.value) {

            message.textContent =
                "Vui lòng chọn ngày dùng bữa.";

        } else if (dateInput.value < todayLocal()) {

            message.textContent =
                "Ngày dùng bữa không hợp lệ.";

        } else if (!selectedTable) {

            message.textContent =
                "Hãy chọn bàn phù hợp với số khách.";

        } else {

            message.textContent =
                `Bạn đã chọn ${selectedTable.dataset.tableName}.`;
        }
    }

    /* =====================================
       CHỌN BÀN
    ===================================== */

    tables.forEach(table => {

        table.addEventListener("click", () => {

            if (table.disabled) return;

            selectedTable =
                selectedTable === table
                    ? null
                    : table;

            refresh();
        });
    });

    async function loadAvailability() {

        const requestId = ++availabilityRequestId;

        selectedTable = null;
        availabilityLoaded = false;
        availabilityError = false;
        dayClosedReason = null;
        slotIsPast = false;
        bookedTableIds = new Set();
        refresh();

        const url = page?.dataset.availabilityUrl;

        if (!url || !dateInput.value || dateInput.value < todayLocal()) {
            return;
        }

        try {
            const response = await fetch(
                `${url}?date=${encodeURIComponent(dateInput.value)}` +
                `&slotId=${encodeURIComponent(slotInput.value)}`,
                { headers: { Accept: "application/json" } }
            );

            // Bỏ kết quả cũ nếu người dùng đã đổi ngày/giờ.
            if (requestId !== availabilityRequestId) return;

            if (!response.ok) {
                availabilityError = true;
                refresh();
                return;
            }

            const data = await response.json();

            if (data.isClosed) {
                dayClosedReason = data.reason || "";
            }

            slotIsPast = Boolean(data.isPastSlot);

            bookedTableIds = new Set(
                (data.unavailableTableIds || []).map(Number)
            );

            availabilityLoaded = true;
        } catch {
            if (requestId !== availabilityRequestId) return;
            availabilityError = true;
        }

        refresh();
    }

    dateInput.addEventListener("change", loadAvailability);
    slotInput.addEventListener("change", loadAvailability);

    guestsInput.addEventListener("change", refresh);

    /* =====================================
       TIẾP TỤC ĐẶT BÀN
    ===================================== */

    function showError(text) {
        message.textContent = text;
        message.classList.add("is-error");
    }

    continueButton.addEventListener("click", () => {

        if (
            !selectedTable ||
            continueButton.disabled ||
            submitting
        ) {
            return;
        }

        // Cần đăng nhập mới được đặt bàn (SRS 2, 3.3).
        if (!isAuthenticated) {
            window.location.href = page.dataset.loginUrl;
            return;
        }

        if (!isCustomer) {
            showError(
                "Tài khoản nhân viên không thể đặt bàn. " +
                "Vui lòng dùng tài khoản khách hàng."
            );
            return;
        }

        // Bước 2: chuyển sang trang điền thông tin cá nhân.
        // Chưa tạo đặt bàn ở bước này; việc tạo (và giữ bàn 10 phút)
        // chỉ xảy ra khi khách xác nhận ở trang tiếp theo.
        const params = new URLSearchParams({
            date: dateInput.value,
            slotId: slotInput.value,
            guests: guestsInput.value,
            tableId: selectedTable.dataset.tableId
        });

        const notes = notesInput?.value.trim();
        if (notes) params.set("notes", notes);

        submitting = true;
        continueButton.disabled = true;
        continueButton.textContent = "Đang chuyển bước tiếp theo...";

        window.location.assign(
            `${page.dataset.detailsUrl}?${params.toString()}`
        );
    });

    // Quay lại bằng nút Back (bfcache): mở khóa nút và tải lại tình trạng bàn.
    window.addEventListener("pageshow", event => {
        if (!event.persisted) return;

        submitting = false;
        continueButton.textContent = "Tiếp tục đặt bàn →";
        loadAvailability();
    });

    renderSeats();
    refresh();
    loadAvailability();

})();
