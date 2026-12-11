(() => {
    const form = document.getElementById("movimentacaoForm");
    const produto = document.getElementById("produtoSelect");
    const tipo = document.getElementById("Tipo");
    const quantidade = document.getElementById("Quantidade");
    const status = document.getElementById("estoqueInfo");
    const salvar = document.getElementById("salvarMovimentacao");
    const formatar = new Intl.NumberFormat("pt-BR").format;

    let saldo = null;
    let consulta;
    let carregando = false;
    let falha = false;

    function atualizarPrevia() {
        const selecionado = Boolean(produto.value);
        const unidades = quantidade.valueAsNumber;
        const tipoValido = tipo.value === "Entrada" || tipo.value === "Saida";
        const completo = tipoValido && Number.isInteger(unidades) && unidades > 0 && unidades <= 2147483647;
        const saldoPrevisto = saldo === null || !completo
            ? null
            : saldo + (tipo.value === "Entrada" ? unidades : -unidades);
        const invalido = saldoPrevisto !== null && (saldoPrevisto < 0 || saldoPrevisto > 2147483647);

        status.classList.toggle("d-none", !selecionado);
        status.classList.toggle("alert-danger", invalido || falha);
        status.classList.toggle("alert-secondary", !invalido && !falha);
        salvar.disabled = carregando || invalido;

        if (carregando) {
            status.textContent = "Consultando saldo atual…";
        } else if (falha) {
            status.textContent = "Não foi possível consultar a prévia. O saldo será conferido ao salvar.";
        } else if (saldo !== null) {
            const atual = "Saldo atual: " + formatar(saldo);
            if (saldoPrevisto === null) {
                status.textContent = atual;
            } else {
                const operacao = tipo.value === "Entrada" ? "Entrada" : "Saída";
                const aviso = saldoPrevisto < 0 ? " · Estoque insuficiente." :
                    saldoPrevisto > 2147483647 ? " · O saldo ultrapassa o limite." : "";
                status.textContent = atual + " · " + operacao + ": " + formatar(unidades) +
                    " · Saldo previsto: " + formatar(saldoPrevisto) + aviso;
            }
        }
    }

    async function carregarSaldo() {
        consulta?.abort();
        const atual = new AbortController();
        consulta = atual;
        saldo = null;
        falha = false;
        carregando = Boolean(produto.value);
        atualizarPrevia();
        if (!carregando) return;

        try {
            const url = new URL(form.dataset.saldoUrl, location.href);
            url.searchParams.set("produtoId", produto.value);
            const resposta = await fetch(url, { signal: atual.signal, cache: "no-store" });
            if (!resposta.ok) throw new Error("Saldo indisponível");

            const valor = await resposta.json();
            if (!Number.isInteger(valor)) throw new Error("Saldo inválido");
            if (consulta === atual) saldo = valor;
        } catch {
            if (consulta === atual) falha = true;
        } finally {
            if (consulta === atual) {
                carregando = false;
                atualizarPrevia();
            }
        }
    }

    produto.addEventListener("change", carregarSaldo);
    tipo.addEventListener("change", atualizarPrevia);
    quantidade.addEventListener("input", atualizarPrevia);
    carregarSaldo();
})();
