(() => {
    const toggleButton = document.getElementById("themeToggle");
    const themeIcon = document.getElementById("themeIcon");
    const root = document.documentElement;
    const logo = document.getElementById("tresbonLogo");
    const header = document.querySelector(".site-header");

    // Cập nhật logo theo giao diện
    function updateTresBonLogo(theme) {
        if (!logo) return;

        const lightLogo = logo.dataset.lightLogo;
        const darkLogo = logo.dataset.darkLogo;

        const targetLogo = theme === "dark"
            ? darkLogo
            : lightLogo;

        if (targetLogo && logo.getAttribute("src") !== targetLogo) {
            logo.src = targetLogo;
        }
    }

    // Cập nhật biểu tượng và nội dung nút giao diện
    function updateThemeButton(theme) {
        if (!toggleButton || !themeIcon) return;

        const isDark = theme === "dark";

        themeIcon.textContent = isDark ? "☼" : "☾";

        const label = isDark
            ? "Chuyển sang chế độ sáng"
            : "Chuyển sang chế độ tối";

        toggleButton.setAttribute("aria-label", label);
        toggleButton.setAttribute("title", label);
    }

    // Áp dụng giao diện
    function applyTheme(theme) {
        const normalizedTheme = theme === "dark" ? "dark" : "light";

        root.dataset.theme = normalizedTheme;

        updateThemeButton(normalizedTheme);
        updateTresBonLogo(normalizedTheme);
    }

    // Đọc giao diện đã lưu
    let savedTheme = root.dataset.theme || "light";

    try {
        savedTheme = localStorage.getItem("tresbon-theme") || savedTheme;
    } catch {
        // Giữ giao diện hiện tại nếu không thể truy cập localStorage.
    }

    applyTheme(savedTheme);

    // Chuyển đổi sáng/tối
    if (toggleButton) {
        toggleButton.addEventListener("click", () => {
            const currentTheme = root.dataset.theme || "light";
            const nextTheme = currentTheme === "dark" ? "light" : "dark";

            applyTheme(nextTheme);

            try {
                localStorage.setItem("tresbon-theme", nextTheme);
            } catch {
                // Chức năng đổi giao diện vẫn hoạt động.
            }
        });
    }

    // Hiệu ứng header khi cuộn
    function updateHeaderScrollState() {
        if (!header) return;

        header.classList.toggle("is-scrolled", window.scrollY > 10);
    }

    updateHeaderScrollState();
    window.addEventListener("scroll", updateHeaderScrollState, {
        passive: true
    });
})();