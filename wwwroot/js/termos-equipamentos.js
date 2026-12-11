(() => {
    const chave = 'estoque.termoEquipamentos.selecao';
    const limite = 50;
    const formulario = document.getElementById('termoSelecionados');
    const lista = document.getElementById('listaSelecaoTermo');
    const contador = document.getElementById('contagemSelecaoTermo');
    const mensagem = document.getElementById('mensagemSelecaoTermo');
    const emitir = document.getElementById('emitirSelecaoTermo');
    const limpar = document.getElementById('limparSelecaoTermo');
    const caixas = [...document.querySelectorAll('[data-item-termo]')];
    const selecionados = new Map();

    try {
        for (const item of JSON.parse(sessionStorage.getItem(chave) || '[]')) {
            if (/^\d+$/.test(item.id) && selecionados.size < limite)
                selecionados.set(item.id, item);
        }
    } catch {
        selecionados.clear();
    }

    function atualizar() {
        const tipos = new Set([...selecionados.values()].map(item => item.tipo));
        if (tipos.size > 1) {
            mensagem.textContent = 'A seleção tem entradas e saídas. Confira se devem constar no mesmo termo.';
            mensagem.hidden = false;
        }
        lista.replaceChildren();
        formulario.querySelectorAll('input[name="movimentacaoIds"]').forEach(campo => campo.remove());
        for (const item of selecionados.values()) {
            const campo = document.createElement('input');
            campo.type = 'hidden';
            campo.name = 'movimentacaoIds';
            campo.value = item.id;
            formulario.append(campo);

            const linha = document.createElement('li');
            linha.className = 'list-group-item d-flex align-items-center justify-content-between gap-2';
            const descricao = document.createElement('span');
            descricao.textContent = [item.nome, item.patrimonio, item.tipo, item.setor].filter(Boolean).join(' · ');
            const remover = document.createElement('button');
            remover.type = 'button';
            remover.className = 'btn btn-sm btn-outline-secondary';
            remover.textContent = 'Remover';
            remover.setAttribute('aria-label', 'Remover movimentação ' + item.id);
            remover.addEventListener('click', () => {
                selecionados.delete(item.id);
                gravar();
            });
            linha.append(descricao, remover);
            lista.append(linha);
        }

        for (const caixa of caixas)
            caixa.checked = selecionados.has(caixa.value);
        contador.textContent = selecionados.size + ' de ' + limite;
        lista.hidden = emitir.disabled = limpar.disabled = selecionados.size === 0;
    }

    function gravar() {
        mensagem.hidden = true;
        try {
            sessionStorage.setItem(chave, JSON.stringify([...selecionados.values()]));
        } catch {
            mensagem.textContent = 'O navegador bloqueou a seleção entre buscas. Os itens marcados valem nesta página.';
            mensagem.hidden = false;
        }
        atualizar();
    }

    for (const caixa of caixas) {
        caixa.addEventListener('change', () => {
            const id = caixa.value;
            if (caixa.checked && selecionados.size >= limite) {
                caixa.checked = false;
                mensagem.textContent = 'Remova um equipamento antes de selecionar outro. O termo aceita até 50.';
                mensagem.hidden = false;
                return;
            }
            if (caixa.checked)
                selecionados.set(id, { id, nome: caixa.dataset.nome, patrimonio: caixa.dataset.patrimonio, tipo: caixa.dataset.tipo, setor: caixa.dataset.setor });
            else
                selecionados.delete(id);
            gravar();
        });
    }

    limpar.addEventListener('click', () => {
        selecionados.clear();
        gravar();
    });
    const revisao = document.getElementById('revisarPatrimoniosTermo');
    const resultados = document.getElementById('resultadoRevisaoTermo');
    const statusRevisao = document.getElementById('statusRevisaoTermo');
    const adicionar = document.getElementById('adicionarRevisaoTermo');
    const revisar = revisao.querySelector('button[type="submit"]');
    let itensRevisados = [];

    revisao.addEventListener('submit', async evento => {
        evento.preventDefault();
        revisar.disabled = true;
        adicionar.hidden = resultados.hidden = true;
        resultados.replaceChildren();
        itensRevisados = [];
        statusRevisao.textContent = 'Consultando patrimônios…';
        try {
            const url = new URL(revisao.action);
            url.search = new URLSearchParams(new FormData(revisao));
            const resposta = await fetch(url, { headers: { Accept: 'application/json' } });
            if (resposta.status === 400) throw new Error(await resposta.text());
            if (!resposta.ok || !resposta.headers.get('content-type')?.includes('application/json'))
                throw new Error('Falha ao consultar a lista. Atualize a página e tente novamente.');

            const linhas = await resposta.json();
            for (const linha of linhas) {
                const li = document.createElement('li');
                li.className = 'list-group-item';
                if (!linha.item) {
                    li.textContent = linha.informado + ' · ' + linha.status;
                } else {
                    const item = linha.item;
                    item.id = String(item.id);
                    item.tipo = item.tipo === 'Saida' ? 'Saída' : item.tipo;
                    const label = document.createElement('label');
                    label.className = 'd-flex align-items-start gap-2';
                    const marcar = document.createElement('input');
                    marcar.type = 'checkbox';
                    marcar.className = 'form-check-input';
                    marcar.disabled = selecionados.has(item.id);
                    marcar.checked = !marcar.disabled;
                    const data = new Date(item.data).toLocaleString('pt-BR');
                    label.append(marcar, [item.nome, item.patrimonio, item.tipo, item.setor, data,
                        marcar.disabled ? 'Já selecionado' : ''].filter(Boolean).join(' · '));
                    li.append(label);
                    if (!marcar.disabled) itensRevisados.push({ item, marcar });
                }
                resultados.append(li);
            }
            resultados.hidden = false;
            adicionar.hidden = itensRevisados.length === 0;
            statusRevisao.textContent = itensRevisados.length + ' disponíveis para seleção. Revise as movimentações antes de adicionar.';
        } catch (erro) {
            statusRevisao.textContent = erro.message;
        } finally {
            revisar.disabled = false;
        }
    });

    adicionar.addEventListener('click', () => {
        const marcados = itensRevisados.filter(({ item, marcar }) => marcar.checked && !selecionados.has(item.id));
        if (marcados.length === 0) {
            statusRevisao.textContent = 'Marque pelo menos uma movimentação disponível.';
            return;
        }
        if (marcados.length + selecionados.size > limite) {
            statusRevisao.textContent = 'O termo ainda tem ' + (limite - selecionados.size) + ' vagas. Desmarque itens ou libere espaço na seleção.';
            return;
        }
        for (const { item, marcar } of marcados) {
            selecionados.set(item.id, item);
            marcar.checked = false;
            marcar.disabled = true;
        }
        gravar();
        statusRevisao.textContent = marcados.length + ' movimentações adicionadas. Revise a seleção antes de emitir o termo.';
    });

    window.addEventListener('pageshow', evento => {
        if (evento.persisted) window.location.reload();
    });
    atualizar();
})();
