(() => {
    const form = document.getElementById("formLote");
    const linhas = document.getElementById("linhasLote");
    const modelo = document.getElementById("modeloLinhaLote");
    const aviso = document.getElementById("loteAviso");
    const tipo = document.getElementById("Tipo");
    const campo = (linha, chave) => linha.querySelector('[data-campo="' + chave + '"]');

    let atualizouPrimeiraVez = false;
    function atualizar() {
        if (atualizouPrimeiraVez) document.getElementById("previaLote")?.remove();
        atualizouPrimeiraVez = true;
        const totais = new Map();
        for (const linha of linhas.children) {
            const produto = campo(linha, "ProdutoId").value;
            const qtd = campo(linha, "Quantidade").valueAsNumber || 0;
            if (produto) totais.set(produto, (totais.get(produto) || 0) + qtd);
        }
        Array.from(linhas.children).forEach((linha, indice) => {
            linha.querySelectorAll("[data-campo]").forEach(input => {
                input.name = "Itens[" + indice + "]." + input.dataset.campo;
            });
            linha.querySelector("[data-remover]").disabled = linhas.children.length <= 1;
            const produto = campo(linha, "ProdutoId");
            const exibir = linha.querySelector(".mov-previa");
            const patrimonio = campo(linha, "Patrimonio");
            const qtd = campo(linha, "Quantidade");
            const exigeUnidade = patrimonio.value.trim() !== "";
            qtd.max = exigeUnidade ? "1" : "2147483647";
            exibir.textContent = "";
            exibir.classList.remove("text-danger");
            if (!produto.value) return;
            const saldo = Number(produto.selectedOptions[0].dataset.saldo);
            const total = totais.get(produto.value);
            const previsto = saldo + (tipo.value === "Entrada" ? total : -total);
            exibir.textContent = "Saldo atual: " + saldo + " · Quantidade no lote: " + total + " · Saldo previsto: " + previsto;
            exibir.classList.toggle("text-danger", previsto < 0 || previsto > 2147483647);
        });
    }

    function adicionar() {
        if (linhas.children.length >= 50) {
            aviso.textContent = "O lote já tem 50 itens.";
            return null;
        }
        linhas.append(modelo.content.cloneNode(true));
        atualizar();
        return linhas.lastElementChild;
    }

    document.getElementById("adicionarLote").addEventListener("click", () => {
        const linha = adicionar();
        if (linha) campo(linha, "ProdutoId").focus();
    });
    linhas.addEventListener("click", event => {
        const remover = event.target.closest("[data-remover]");
        if (remover && linhas.children.length > 1) {
            remover.closest(".mov-lote-linha").remove();
            atualizar();
        }
    });
    form.addEventListener("input", atualizar);
    form.addEventListener("change", atualizar);
    let filaLeituras = Promise.resolve();

    const campoLista = document.getElementById("patrimoniosLote");
    const botaoImportar = document.getElementById("importarPatrimoniosLote");
    botaoImportar.addEventListener("click", () => {
        const codigos = campoLista.value.split(/[\r\n,;\t]+/).map(codigo => codigo.trim().toUpperCase()).filter(Boolean);
        if (codigos.length === 0 || codigos.length > 50 || codigos.some(codigo => codigo.length > 120)) {
            aviso.textContent = "Informe de 1 a 50 patrimônios, com até 120 caracteres cada.";
            return;
        }

        const unicos = [...new Set(codigos)];
        botaoImportar.disabled = true;
        filaLeituras = filaLeituras.then(async () => {
            const jaIncluidos = new Set([...linhas.children].map(linha => campo(linha, "Patrimonio").value.trim().toUpperCase()));
            const novos = unicos.filter(codigo => !jaIncluidos.has(codigo));
            const espaco = 50 - linhas.children.length + [...linhas.children]
                .filter(linha => !campo(linha, "ProdutoId").value && !campo(linha, "Patrimonio").value).length;
            if (novos.length > espaco) {
                aviso.textContent = "A lista ultrapassa o espaço disponível no lote. Revise a quantidade de itens.";
                return;
            }

            for (const codigo of novos) await preencherPatrimonio(codigo);
            const semProduto = [...linhas.children].filter(linha =>
                novos.includes(campo(linha, "Patrimonio").value) && !campo(linha, "ProdutoId").value).length;
            aviso.textContent = novos.length + " incluídos · " + (codigos.length - novos.length) +
                " repetidos ou já incluídos · " + semProduto + " aguardam seleção de produto.";
        }).catch(() => {
            aviso.textContent = "A inclusão foi interrompida. Confira os itens adicionados ao lote.";
        }).finally(() => { botaoImportar.disabled = false; });
    });

    async function preencherPatrimonio(codigo) {
        const atual = codigo.trim().toUpperCase();
        if (Array.from(linhas.children).some(l => campo(l, "Patrimonio").value.trim().toUpperCase() === atual)) {
            aviso.textContent = "Patrimônio já incluído: " + atual;
            return;
        }
        const linha = Array.from(linhas.children).find(l => !campo(l, "ProdutoId").value && !campo(l, "Patrimonio").value) || adicionar();
        if (!linha) return;
        campo(linha, "Patrimonio").value = atual;
        campo(linha, "Quantidade").value = 1;
        try {
            const url = new URL(form.dataset.consulta, location.href);
            url.searchParams.set("patrimonio", atual);
            const resposta = await fetch(url);
            if (!resposta.ok) throw new Error("Produto indisponível");
            const item = await resposta.json();
            if (linha.isConnected && campo(linha, "Patrimonio").value === atual) {
                campo(linha, "ProdutoId").value = String(item.produtoId);
                aviso.textContent = "Patrimônio incluído: " + atual;
            }
        } catch {
            aviso.textContent = "Selecione o produto do patrimônio " + atual + ".";
        }
        atualizar();
    }

    atualizar();
})();
