(() => {
    const form = document.getElementById('correcaoLote');
    const origem = document.getElementById('ProdutoOrigemId');
    const campo = document.getElementById('Patrimonios');
    const historico = document.querySelector('input[type="checkbox"][name="CorrigirHistorico"]');
    const filtro = document.getElementById('filtroPatrimoniosCorrecao');
    const lista = document.getElementById('listaPatrimoniosCorrecao');
    const status = document.getElementById('statusPatrimoniosCorrecao');
    const selecionados = new Set(campo.value.split(/[\r\n,;\t]+/).map(c => c.trim().toUpperCase()).filter(Boolean));
    let itens = [];
    let consulta;
    let pronta = false;

    function impedimento(item) {
        return item.impedimento || (item.historico > 1 && !historico.checked ? 'Ative Corrigir histórico completo' : '');
    }

    function atualizar() {
        campo.value = [...selecionados].join('\n');
        for (const botao of form.querySelectorAll('button[type="submit"]'))
            botao.disabled = !pronta || selecionados.size === 0;
        if (pronta) status.textContent = itens.length === 0
            ? 'Nenhum patrimônio com movimentação neste produto.'
            : selecionados.size + ' de 50 selecionados · ' + itens.length + ' cadastrados';
    }

    function invalidarPrevia() {
        form.querySelector('button[name="confirmar"]')?.remove();
    }

    function desenhar() {
        lista.replaceChildren();
        const busca = filtro.value.trim().toUpperCase();
        for (const item of itens) {
            if (!item.codigo.includes(busca) && !(item.setor || '').toUpperCase().includes(busca)) continue;
            const linha = document.createElement('label');
            linha.className = 'list-group-item d-flex align-items-center gap-2';
            const caixa = document.createElement('input');
            caixa.type = 'checkbox';
            caixa.className = 'form-check-input';
            const bloqueio = impedimento(item);
            caixa.disabled = Boolean(bloqueio);
            caixa.checked = selecionados.has(item.codigo);
            caixa.addEventListener('change', () => {
                if (caixa.checked && selecionados.size >= 50) {
                    caixa.checked = false;
                    status.textContent = 'O limite é de 50 patrimônios por correção.';
                    return;
                }
                if (caixa.checked) selecionados.add(item.codigo);
                else selecionados.delete(item.codigo);
                invalidarPrevia();
                atualizar();
            });
            linha.append(caixa, [item.codigo, item.setor, bloqueio ||
                (item.historico > 1 ? item.historico + ' movimentações na sequência' : 'Pode corrigir')]
                .filter(Boolean).join(' · '));
            lista.append(linha);
        }
    }

    async function carregar() {
        consulta?.abort();
        const atual = new AbortController();
        consulta = atual;
        pronta = false;
        itens = [];
        lista.replaceChildren();
        filtro.disabled = true;
        atualizar();
        if (!origem.value) {
            status.textContent = 'Escolha o produto de origem.';
            return;
        }

        status.textContent = 'Buscando patrimônios cadastrados…';
        try {
            const url = new URL(form.dataset.consulta, location.href);
            url.searchParams.set('produtoOrigemId', origem.value);
            const resposta = await fetch(url, { signal: atual.signal, headers: { Accept: 'application/json' } });
            if (!resposta.ok || !resposta.headers.get('content-type')?.includes('application/json'))
                throw new Error();
            const dados = await resposta.json();
            if (atual.signal.aborted) return;
            itens = dados;
            const aptos = new Set(itens.filter(item => !impedimento(item)).map(item => item.codigo));
            for (const codigo of selecionados) {
                if (!aptos.has(codigo)) {
                    selecionados.delete(codigo);
                    invalidarPrevia();
                }
            }
            pronta = true;
            filtro.disabled = itens.length === 0;
            desenhar();
            atualizar();
        } catch {
            if (!atual.signal.aborted)
                status.textContent = 'Não foi possível carregar os patrimônios. Troque o produto ou recarregue a página.';
        }
    }

    origem.addEventListener('change', () => {
        selecionados.clear();
        filtro.value = '';
        invalidarPrevia();
        carregar();
    });
    historico.addEventListener('change', () => {
        for (const item of itens) if (impedimento(item)) selecionados.delete(item.codigo);
        invalidarPrevia();
        desenhar();
        atualizar();
    });
    filtro.addEventListener('input', desenhar);
    carregar();
})();
