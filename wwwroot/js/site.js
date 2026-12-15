function normalizarTextoDeBusca(valor) {
    return String(valor)
        .normalize("NFD")
        .replace(/[\u0300-\u036f]/g, "")
        .toLocaleLowerCase("pt-BR");
}

document.querySelectorAll("[data-table-search]").forEach((campo) => {
    const tabelaId = campo.getAttribute("data-table-search");
    const tabela = tabelaId ? document.getElementById(tabelaId) : null;
    if (!tabela) {
        console.error(`Campo de busca aponta para uma tabela inexistente: ${tabelaId}`);
        return;
    }

    const contadorId = campo.getAttribute("data-table-search-count");
    const contador = contadorId ? document.getElementById(contadorId) : null;
    if (contadorId && !contador) {
        console.error(`Campo de busca aponta para um contador inexistente: ${contadorId}`);
    }

    const linhas = Array.from(tabela.querySelectorAll("tbody tr"));
    const atualizarResultados = () => {
        const termo = normalizarTextoDeBusca(campo.value.trim());
        let visiveis = 0;

        linhas.forEach((linha) => {
            const valoresDeFormulario = Array.from(
                linha.querySelectorAll("input:not([type='hidden']), select, textarea")
            ).map((controle) => {
                if (controle instanceof HTMLInputElement && controle.type === "checkbox") {
                    return controle.checked ? "ativo sim" : "ativo nao";
                }
                return controle.value;
            });
            const conteudo = normalizarTextoDeBusca(
                `${linha.textContent || ""} ${valoresDeFormulario.join(" ")}`
            );
            const corresponde = conteudo.includes(termo);
            linha.hidden = !corresponde;
            if (corresponde) {
                visiveis++;
            }
        });

        if (contador) {
            contador.textContent = termo
                ? `${visiveis} resultado(s)`
                : `${visiveis} registro(s)`;
        }
    };

    campo.addEventListener("input", atualizarResultados);
    atualizarResultados();
});
