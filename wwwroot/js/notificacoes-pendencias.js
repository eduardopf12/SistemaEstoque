(() => {
    const link = document.getElementById("indicadorPendencias");
    if (!link) return;

    const contador = link.querySelector(".studio-notificacao-contador");
    const status = document.getElementById("statusNotificacoes");
    let consultando = false;
    let ultimoResumo;

    async function atualizar() {
        if (document.hidden || consultando) return;
        consultando = true;
        try {
            const resposta = await fetch(link.dataset.resumoUrl, {
                cache: "no-store",
                headers: { Accept: "application/json" }
            });
            if (!resposta.ok || !resposta.headers.get("content-type")?.includes("application/json")) return;

            const { aprovacoes, recebimentosAtrasados, garantiasAtrasadas, total } = await resposta.json();
            if (![aprovacoes, recebimentosAtrasados, garantiasAtrasadas, total].every(valor => Number.isInteger(valor) && valor >= 0)) return;
            contador.hidden = total === 0;
            contador.textContent = total > 99 ? "99+" : String(total);

            const partes = [];
            if (aprovacoes) partes.push(aprovacoes === 1 ? "1 aprovação pendente" : aprovacoes + " aprovações pendentes");
            if (recebimentosAtrasados) partes.push(recebimentosAtrasados === 1
                ? "1 recebimento atrasado" : recebimentosAtrasados + " recebimentos atrasados");
            if (garantiasAtrasadas) partes.push(garantiasAtrasadas === 1 ? "1 garantia atrasada" : garantiasAtrasadas + " garantias atrasadas");
            const resumo = partes.length ? partes.join(" e ") : "Nenhuma pendência para o seu perfil";
            link.setAttribute("aria-label", "Notificações de pendências: " + resumo);
            link.title = resumo;
            if (ultimoResumo !== resumo) status.textContent = resumo;
            ultimoResumo = resumo;
        } catch {
            // Em caso de falha transitória, o último total e o acesso à Central continuam disponíveis.
        } finally {
            consultando = false;
        }
    }

    atualizar();
    window.setInterval(atualizar, 60000);
    document.addEventListener("visibilitychange", atualizar);
})();
