for (const catalogo of document.querySelectorAll("[data-catalogo-local]")) {
    const campo = document.getElementById(catalogo.dataset.catalogoLocal);
    const busca = catalogo.querySelector("[data-catalogo-busca]");
    const regiao = catalogo.querySelector("[data-catalogo-regiao]");
    const grupos = catalogo.querySelectorAll("[data-regiao]");
    const vazio = catalogo.querySelector("[data-catalogo-vazio]");
    const normalizar = valor => valor.normalize("NFD").replace(/\p{M}|\s+|[_-]/gu, "").toUpperCase();

    function filtrar() {
        const termo = normalizar(busca.value);
        let encontrados = 0;
        for (const grupo of grupos) {
            let total = 0;
            for (const opcao of grupo.querySelectorAll("[data-local]")) {
                const visivel = (!regiao.value || regiao.value === grupo.dataset.regiao)
                    && normalizar(opcao.dataset.local).includes(termo);
                opcao.hidden = !visivel;
                if (visivel) total++;
            }
            grupo.hidden = total === 0;
            encontrados += total;
        }
        vazio.hidden = encontrados > 0;
    }

    busca.addEventListener("input", filtrar);
    regiao.addEventListener("change", filtrar);
    busca.addEventListener("keydown", event => {
        if (event.key === "Enter") event.preventDefault();
    });
    catalogo.addEventListener("click", event => {
        const opcao = event.target.closest("[data-local]");
        if (!opcao) return;
        campo.value = opcao.dataset.local;
        campo.dispatchEvent(new Event("input", { bubbles: true }));
        campo.dispatchEvent(new Event("change", { bubbles: true }));
        catalogo.open = false;
        campo.focus();
    });
    catalogo.addEventListener("keydown", event => {
        if (event.key !== "Escape" || !catalogo.open) return;
        catalogo.open = false;
        catalogo.querySelector("summary").focus();
    });
}
