(() => {
    const perfil = document.getElementById("Perfil");
    const painel = document.getElementById("previa-perfil");
    if (!perfil || !painel) return;

    const dados = JSON.parse(document.getElementById("perfil-dados").textContent);
    const anterior = dados[painel.dataset.original] ?? [];
    const lista = document.getElementById("perfil-acessos");
    const alteracoes = document.getElementById("perfil-alteracoes");

    function adicionarTexto(pai, tag, texto) {
        const elemento = document.createElement(tag);
        elemento.textContent = texto;
        pai.append(elemento);
    }

    function atualizar() {
        const selecionado = dados[perfil.value] ?? [];
        lista.replaceChildren();
        alteracoes.replaceChildren();

        for (const acesso of selecionado) adicionarTexto(lista, "li", acesso);
        const adicionados = selecionado.filter(acesso => !anterior.includes(acesso));
        const retirados = anterior.filter(acesso => !selecionado.includes(acesso));

        if (adicionados.length) adicionarTexto(alteracoes, "div", "Passa a poder: " + adicionados.join("; ") + ".");
        if (retirados.length) adicionarTexto(alteracoes, "div", "Deixa de poder: " + retirados.join("; ") + ".");
        if (!adicionados.length && !retirados.length && selecionado.length) {
            adicionarTexto(alteracoes, "div", "Sem mudança nas permissões.");
        }
    }

    perfil.addEventListener("change", atualizar);
    atualizar();
})();
