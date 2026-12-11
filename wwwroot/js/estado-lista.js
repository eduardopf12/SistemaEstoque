(() => {
    const forms = document.querySelectorAll("form[data-loading-lista]");
    for (const form of forms) {
        let atual;
        let texto;
        form.addEventListener("submit", event => {
            if (event.defaultPrevented || atual) return;
            atual = event.submitter;
            if (!atual) return;
            texto = atual.textContent;
            form.setAttribute("aria-busy", "true");
            atual.textContent = "Filtrando…";
        });
        window.addEventListener("pageshow", () => {
            if (!atual) return;
            form.removeAttribute("aria-busy");
            atual.textContent = texto;
            atual = undefined;
        });
    }
})();
