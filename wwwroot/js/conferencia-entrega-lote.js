(() => {
    const painel = document.getElementById("conferenciaEntrega");
    if (!painel) return;

    const campo = document.getElementById("codigoConferenciaEntrega");
    const retorno = document.getElementById("retornoEntrega");
    const resumo = document.getElementById("resumoEntrega");
    const linhas = [...document.querySelectorAll("[data-patrimonio-entrega]")];
    const normalizar = valor => valor.trim().toUpperCase();
    const esperados = new Set(linhas.map(linha => normalizar(linha.dataset.patrimonioEntrega)).filter(Boolean));
    const chave = "estoque.conferenciaEntrega." + painel.dataset.lote;
    const conferidos = new Set();
    try {
        for (const codigo of JSON.parse(sessionStorage.getItem(chave) || "[]")) {
            if (esperados.has(codigo)) conferidos.add(codigo);
        }
    } catch {
        conferidos.clear();
    }

    function atualizar() {
        resumo.textContent = conferidos.size + " de " + esperados.size + " conferidos · " +
            (esperados.size - conferidos.size) + " pendentes nesta aba.";
        for (const linha of linhas) {
            const codigo = normalizar(linha.dataset.patrimonioEntrega);
            if (!codigo) continue;
            const estado = linha.querySelector("[data-estado-entrega]");
            estado.textContent = conferidos.has(codigo) ? "Conferido" : "Pendente";
            estado.classList.toggle("text-success", conferidos.has(codigo));
        }
    }

    function conferir(valor) {
        const codigo = normalizar(String(valor));
        if (!codigo) return;
        campo.value = "";
        retorno.classList.toggle("text-danger", !esperados.has(codigo));
        if (!esperados.has(codigo)) {
            retorno.textContent = codigo + " está fora deste lote.";
            return;
        }
        retorno.textContent = codigo + (conferidos.has(codigo) ? " já foi conferido." : " conferido.");
        conferidos.add(codigo);
        try { sessionStorage.setItem(chave, JSON.stringify([...conferidos])); } catch { /* Seleção em memória. */ }
        atualizar();
    }

    document.getElementById("formConferenciaEntrega").addEventListener("submit", evento => {
        evento.preventDefault();
        conferir(campo.value);
        campo.focus();
    });
    atualizar();
})();
