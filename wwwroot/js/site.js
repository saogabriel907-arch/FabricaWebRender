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

    const filtroCategoriaId = campo.getAttribute("data-table-category-filter");
    const filtroCategoria = filtroCategoriaId ? document.getElementById(filtroCategoriaId) : null;
    if (filtroCategoriaId && !(filtroCategoria instanceof HTMLSelectElement)) {
        console.error(`Campo de busca aponta para um filtro de categoria inexistente: ${filtroCategoriaId}`);
    }

    const filtroAtivoId = campo.getAttribute("data-table-active-filter");
    const filtroAtivo = filtroAtivoId ? document.getElementById(filtroAtivoId) : null;
    if (filtroAtivoId && !(filtroAtivo instanceof HTMLSelectElement)) {
        console.error(`Campo de busca aponta para um filtro de situação inexistente: ${filtroAtivoId}`);
    }

    const linhas = Array.from(tabela.querySelectorAll("tbody tr"));
    const atualizarResultados = () => {
        const termo = normalizarTextoDeBusca(campo.value.trim());
        const categoriaSelecionada = filtroCategoria instanceof HTMLSelectElement
            ? filtroCategoria.value
            : "todos";
        const statusSelecionado = filtroAtivo instanceof HTMLSelectElement
            ? filtroAtivo.value
            : "todos";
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
            const categoria = normalizarTextoDeBusca(linha.dataset.category || "");
            const correspondeCategoria = categoriaSelecionada === "todos" ||
                (categoriaSelecionada === "bobina" && categoria.includes("bobina")) ||
                (categoriaSelecionada === "fardo" && categoria.includes("fardo")) ||
                (categoriaSelecionada === "materia-prima" &&
                    categoria.includes("materia") && categoria.includes("prima")) ||
                (categoriaSelecionada === "produto-acabado" && categoria.includes("produto"));
            const ativo = linha.dataset.active === "true";
            const correspondeStatus = statusSelecionado === "todos" ||
                (statusSelecionado === "ativos" && ativo) ||
                (statusSelecionado === "inativos" && !ativo);
            const corresponde = correspondeCategoria && correspondeStatus && conteudo.includes(termo);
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
    filtroCategoria?.addEventListener("change", atualizarResultados);
    filtroAtivo?.addEventListener("change", atualizarResultados);
    atualizarResultados();
});
