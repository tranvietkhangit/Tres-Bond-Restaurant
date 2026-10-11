
document.addEventListener("DOMContentLoaded", function () {
    const backToTop = document.getElementById("backToTop");

    if (!backToTop) {
        return;
    }

    const scrollThreshold = 300;

    function updateBackToTop() {
        if (window.scrollY > scrollThreshold) {
            backToTop.classList.add("is-visible");
            backToTop.setAttribute("aria-hidden", "false");
            backToTop.setAttribute("tabindex", "0");
        } else {
            backToTop.classList.remove("is-visible");
            backToTop.setAttribute("aria-hidden", "true");
            backToTop.setAttribute("tabindex", "-1");
        }
    }

    backToTop.addEventListener("click", function () {
        window.scrollTo({
            top: 0,
            behavior: window.matchMedia(
                "(prefers-reduced-motion: reduce)"
            ).matches ? "auto" : "smooth"
        });
    });

    window.addEventListener("scroll", updateBackToTop, {
        passive: true
    });

    updateBackToTop();
});
