using Microsoft.Playwright;
using EasyNota_DES.Models;
using System;
using System.Threading.Tasks;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Primitives;

namespace EasyNota_DES.Services
{
    public class EmissaoNFPlaywright : IAsyncDisposable

    {
        private IPlaywright? _playwright;
        private IBrowser? _browser;
        private IBrowserContext? _context;
        private IPage? _page;

        //Método para iniciar Playwright e o navegador
        public async Task IniciarNavegadorAsync(bool headless = false)
        {
            if (_browser != null)
            {
                return;
            }

            _playwright = await Playwright.CreateAsync();

            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Channel = "msedge",
                Headless = headless
            });

            _context = await _browser.NewContextAsync(new BrowserNewContextOptions
            {
                AcceptDownloads = true
            });

            _page = await _context.NewPageAsync();

        }

        //Método para realizar login
        public async Task FazerLoginAsync(string urlLogin, string usuario, string senha)
        {

            await IniciarNavegadorAsync();

            await _page!.GotoAsync(urlLogin, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.NetworkIdle
            });

            await _page.FillAsync("#Inscricao", usuario);
            await _page.FillAsync("#Senha", senha);
            //await _page.ClickAsync("button[type='submit']");
            await _page.GetByRole(AriaRole.Button, new() { Name = "Entrar" }).ClickAsync();
        }

        /* Método para aguardar interação do usuário - Human in the Loop
         Aguarda confirmacao ou mudança de estado da página*/
        public async Task HITLAsync(Task confirmacaoManualTask)
        {

            await Task.WhenAny(
                confirmacaoManualTask,
                _page!.WaitForLoadStateAsync(LoadState.NetworkIdle)
                );

        }

        //Método para capturar o número da nota pós emissão
        public async Task<string> CapturarNumeroNotaAsync(string seletor)
        {

            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            if (!string.IsNullOrWhiteSpace(seletor))
            {

                var locator = _page.Locator(seletor).First;

                try
                {
                    await locator.WaitForAsync(new LocatorWaitForOptions
                    {
                        State = WaitForSelectorState.Visible,
                        Timeout = 3000
                    });

                    var valor = await locator.InputValueAsync();

                    if (string.IsNullOrWhiteSpace(valor))
                    {
                        valor = await locator.InnerTextAsync();
                    }

                    if (!string.IsNullOrWhiteSpace(valor))
                    {
                        return valor.Trim();
                    }

                }
                catch
                {
                    //#TODO construir fallback estrutural caso nao ache o seletor em 3seg
                }
            }

            var numeroFallback = await _page.EvaluateAsync<string?>(
                @"() => {
                const labels = Array.from(document.querySelectorAll('label, span, strong, dt, div'));
                const rotuloNumero = labels.find(el => {
                    const texto = (el.textContent || '').trim();
                    return texto === 'Número' || texto === 'Número:' || texto.startsWith('Número');
                });

                if (!rotuloNumero) return null;

                // Procura o contêiner mais próximo (ex.: form-group, row, card, col) para ler o valor associado.
                const container = rotuloNumero.closest('.form-group, .row, .mb-3, .col-md-3, .col-md-4, .col-sm-6, div, tr') || rotuloNumero.parentElement;
                if (!container) return null;

                const input = container.querySelector('input, select, textarea');
                if (input && input.value && input.value.trim()) {
                    return input.value.trim();
                }

                // Caso seja um texto estático ao lado/abaixo do rótulo, ignora o próprio texto do rótulo.
                const candidatosTexto = Array.from(container.querySelectorAll('span, p, div, dd, strong'))
                    .filter(el => el !== rotuloNumero && !el.contains(rotuloNumero));

                for (const cand of candidatosTexto) {
                    const txt = (cand.innerText || cand.textContent || '').trim();
                    if (txt && txt.toLowerCase() !== 'número' && txt.toLowerCase() !== 'número:') {
                        return txt;
                    }
                }

                return null;
                }");

            if (!string.IsNullOrWhiteSpace(numeroFallback))
            {
                return numeroFallback.Trim();

            }

            throw new InvalidOperationException("Não foi possivel capturar o número da nota.");

        }

        //Liberando contexto, navegador e instancia depois de usar
        public async ValueTask DisposeAsync()
        {
            if (_context is not null)
            {
                await _context.DisposeAsync();
            }

            if (_browser is not null)
            {
                await _browser.DisposeAsync();
            }

            _playwright?.Dispose();

        }

        //Método para capturar o numero da nota pós-emissão para uso posterior
        public async Task<(string NumeroNota, string CaminhoTempPdf)> CapturaNumNFGeraPdfTempAsync(string seletorNumNota, string caminhoTempPdf, params string[] seletoresAbas)
        {
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }


            var numeroNota = await CapturarNumeroNotaAsync(seletorNumNota);

            var caminhoGerado = await GerarPdfNotaAsync(caminhoTempPdf, seletoresAbas);

            return (numeroNota, caminhoGerado);

        }

        //Método para gerar o arquivo PDF da nota fiscal a partir da visualização atual do navegador,
        //exibindo temporariamente os painéis das abas (hidden/visible) para incluir todo
        //o conteúdo e salvando o resultado em um caminho temporário para posterior
        //organização do arquivo.
        public async Task<string> GerarPdfNotaAsync(
            string caminhoTemporarioPdf, params string[] seletoresAbas)
        {

            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            if (string.IsNullOrWhiteSpace(caminhoTemporarioPdf))
            {
                throw new ArgumentException("O caminho temporário do PDF é obrigatório", nameof(caminhoTemporarioPdf));

            }

            var pastaTemporaria = Path.GetDirectoryName(caminhoTemporarioPdf);

            if (!string.IsNullOrWhiteSpace(pastaTemporaria))
            {
                Directory.CreateDirectory(pastaTemporaria);
            }

            //Se nenhum seletor tiver sido selecionado usa o padrão do site
            var paineis = (seletoresAbas is { Length: > 0 })
                ? seletoresAbas
                : new[] { "#nfse", "#pessoas", "#servicos", "#tributacao" };

            //Usa JavaScript para mudar propriedades style dos elementos para visible para que fiquem
            //visíveis na página e possam ser impressos no pdf. Isso evita ter que clicar em cada aba,
            //aguardar renderizacao e só então capturar dados.

            var estilosOriginais = await _page.EvaluateAsync<Dictionary<string, string?>>(
                @"(seletores) => {
                const originais = {};
                for (const seletor of seletores){
                const elemento = document.querySelector(seletor);
                if (elemento) {
                    originais[seletor] = elemento.getAttribute('style');
                    elemento.style.display = 'block';
                    elemento.style.visibility = 'visible';
                    elemento.style.opacity = '1';
                    }
                }
                return originais;
            }", paineis);


            try
            {
                var cdpSession = await _page.Context.NewCDPSessionAsync(_page);

                var parametrosPdf = new Dictionary<string, object>
                {
                    ["printBackground"] = true,
                    ["paperWidth"] = 8.27,
                    ["paperHeight"] = 11.69
                };


                var respostaCdp = await cdpSession.SendAsync("Page.printToPDF", parametrosPdf);

                if (respostaCdp is not { } elementoCdp)
                {
                    throw new InvalidOperationException("Não foi possivel obter a resposta do CDP ao gerar o PDF");

                }

                var pdfBase64 = elementoCdp.GetProperty("data").GetString();

                if (string.IsNullOrWhiteSpace(pdfBase64))
                {
                    throw new InvalidOperationException("Não foi possível obter o conteúdo do PDF a partir da página");

                }

                var bytesPdf = Convert.FromBase64String(pdfBase64);
                await File.WriteAllBytesAsync(caminhoTemporarioPdf, bytesPdf);

                return caminhoTemporarioPdf;


            }

            finally
            {
                await _page.EvaluateAsync(
                    @"(originais) => {
                        for (const [seletor, estiloAnterior] of Object.entries(originais || {})) {
                            const elemento = document.querySelector(seletor);
                            if (elemento) {
                                if (estiloAnterior == null) {
                                    elemento.removeAttribute ('style');
                                } else {
                                    elemento.setAttribute('style', estiloAnterior);
                                }
                            }
                        }
                    }", estilosOriginais);

            }


        }

        //Método para construir caminho temporario da nota 
        public async Task<(bool Sucesso, string Mensagem, string? CaminhoFinalPdf)> ConstroiTempPathPdfNFAsync(string notaFiscalId, string seletorNumNota, string caminhoTempPdf, OrganizadorNFsService organizadorNFsService, params string[] seletoresAbas)
        {

            if (string.IsNullOrWhiteSpace(notaFiscalId))
            {
                return (false, "O identificador da nota fiscal é obrigatório", null);
            }

            if (organizadorNFsService is null)
            {
                throw new ArgumentNullException(nameof(organizadorNFsService));

            }

            var (_, caminhoGerado) = await CapturaNumNFGeraPdfTempAsync(
                seletorNumNota,
                caminhoTempPdf,
                seletoresAbas);

            return await organizadorNFsService.OrganizarNFsAsync(notaFiscalId, caminhoGerado);

        }

        //Método que registra e faz a organização final do pdf
        public async Task<(bool Sucesso, string Mensagem, string? CaminhoFinalPdf, EasyNota_DES.Models.NotaFiscal? NotaFiscal)> RegistrarOrganizarNFAsync(string pagamentoId, DateOnly? dataEmissao, string seletorNumNota, string caminhoTempPdf, NotaFiscalService notaFiscalService, OrganizadorNFsService organizadorNFsService, bool moverArquivoTemp = false, params string[] seletoresAbas)
        {

            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            if (notaFiscalService is null)
            {
                throw new ArgumentNullException(nameof(notaFiscalService));
            }

            if (organizadorNFsService is null)
            {
                throw new ArgumentNullException(nameof(organizadorNFsService));
            }

            var numeroNota = await CapturarNumeroNotaAsync(seletorNumNota);

            var resultadoEmissao = await notaFiscalService.EmitirNFAsync(pagamentoId, numeroNota, dataEmissao);

            if (!resultadoEmissao.Sucesso || resultadoEmissao.NotaFiscal is not { } notaFiscalEmitida)
            {
                return (false, resultadoEmissao.Mensagem, null, null);
            }

            var caminhoGerado = await GerarPdfNotaAsync(caminhoTempPdf, seletoresAbas);

            var resultadoOrganizacao = await organizadorNFsService.OrganizarNFsAsync(notaFiscalEmitida.Id, caminhoGerado, moverArquivoTemp);


            return (
                resultadoOrganizacao.Sucesso,
                resultadoOrganizacao.Mensagem,
                resultadoOrganizacao.CaminhoFinal,
                notaFiscalEmitida);

        }

        //Método para fazer login somente com as credenciais da sessao ativa do usuario
        public async Task GarantirLoginSessaoAsync(string urlLogin, string cpf, string senha)
        {
            if (string.IsNullOrWhiteSpace(urlLogin))
            {
                throw new ArgumentNullException("A url de login é obrigatória");
            }

            if (string.IsNullOrWhiteSpace(cpf) || string.IsNullOrWhiteSpace(senha))
            {
                throw new ArgumentNullException("As credenciais cpf e senha são obrigatórias");
            }

            await IniciarNavegadorAsync();

            var urlAtual = _page!.Url;
            if (string.IsNullOrWhiteSpace(urlAtual) ||
                    urlAtual.Equals("about:blank", StringComparison.OrdinalIgnoreCase) ||
                    urlAtual.Contains("login", StringComparison.OrdinalIgnoreCase))
            {

                await FazerLoginAsync(urlLogin, cpf, senha);
            }

        }

        #region METODOS DE NAVEGACAO E PREENCHIMENTO

        //Abrir pagina onde é gerada nova NF completa
        public async Task AbriNovaNFCompletaAsync(string urlPessoas = "https://www.nfse.gov.br/EmissorNacional/DPS/Pessoas")
        {
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            await _page.GotoAsync(urlPessoas, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded
            });


        }

        //Aguarda o preenchimento de campo
        private async Task AguardarPreencherCampoAsync(string seletorCampo, int timeoutMs = 3000)
        {
            // Garante que a página ativa esteja inicializada antes de avaliar o DOM.
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            var locator = _page.Locator(seletorCampo).First;

            try
            {
                // Aguarda o elemento existir no DOM antes de verificar seu conteúdo.
                await locator.WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Attached,
                    Timeout = timeoutMs
                });

                // Aguarda até que o campo tenha algum valor (input) ou texto não vazio.
                await _page.WaitForFunctionAsync(
                    @"([seletor]) => {
                const el = document.querySelector(seletor);
                if (!el) return false;
                const val = ('value' in el ? el.value : '') || el.innerText || el.textContent || '';
                return val.trim().length > 0;
            }",
                    new[] { seletorCampo },
                    new PageWaitForFunctionOptions { Timeout = timeoutMs });
            }
            catch (TimeoutException)
            {
                // Permite seguir o fluxo mesmo que o portal não preencha o campo automaticamente no prazo.
            }
        }

        /// Preenche a página "Pessoas" (/EmissorNacional/DPS/Pessoas) da emissão da NFS-e clica em Avançar
        public async Task PreencherPessoasAsync(string cpfPaciente, DateOnly dataConsulta, string? telefone = null, string? email = null, string? cep = null, string? numeroLogradouro = null, string? complemento = null)
        {
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            await _page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

            // 1. Preenche informações IBS/CBS -> Sim
            var radioIbsCbsSim = _page.Locator("input[name='PreencherInfoIBSCBS'][value='1']").First;
            if (!await radioIbsCbsSim.IsCheckedAsync())
            {
                var labelIbsCbsSim = _page.Locator("label").Filter(new() { Has = radioIbsCbsSim }).First;
                await labelIbsCbsSim.ClickAsync();
            }

            // 2. Data de Competência -> Data da consulta no formato dd/MM/yyyy.
            var campoDataCompetencia = _page.Locator("#DataCompetencia").First;
            var dataFormatada = dataConsulta.ToString("dd.MM.yyyy");

            // Foca o campo e aguarda brevemente antes de limpar.
            await campoDataCompetencia.ClickAsync();
            await _page.WaitForTimeoutAsync(200);

            await campoDataCompetencia.PressAsync("Control+A");
            await _page.WaitForTimeoutAsync(100);
            await campoDataCompetencia.PressAsync("Backspace");
            await _page.WaitForTimeoutAsync(150);

            // Digita caractere a caractere com pequeno intervalo para dar tempo a máscaras/scripts.
            await campoDataCompetencia.PressSequentiallyAsync(dataFormatada, new LocatorPressSequentiallyOptions
            {
                Delay = 60
            });
            await _page.WaitForTimeoutAsync(250);

            // Sai do campo com Tab após a digitação concluída.
            await campoDataCompetencia.PressAsync("Tab");
            await _page.WaitForTimeoutAsync(200);


            //2.1 Campo Prestador já vem marcado por default. Nenhuma ação aqui

            // 3. Compra governamental -> Não (value="0").
            await _page.WaitForTimeoutAsync(400);

            var radioCompraGovNao = _page.Locator("input[name='EhCompraGovernamental'][value='0']").First;
            await radioCompraGovNao.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Attached,
                Timeout = 10000
            });

            var jaMarcado = await radioCompraGovNao.IsCheckedAsync();
            var estaDesabilitado = await radioCompraGovNao.IsDisabledAsync();

            if (!jaMarcado && !estaDesabilitado)
            {
                var labelCompraGovNao = _page.Locator("label").Filter(new() { Has = radioCompraGovNao }).First;
                await labelCompraGovNao.ScrollIntoViewIfNeededAsync();
                await _page.WaitForTimeoutAsync(250);

                await labelCompraGovNao.ClickAsync(new LocatorClickOptions { Timeout = 5000 });
                await _page.WaitForTimeoutAsync(350);

                // Garante que o "Não" (value='0') permaneceu marcado após os scripts de mudança do portal.
                if (!await radioCompraGovNao.IsCheckedAsync())
                {
                    await labelCompraGovNao.ClickAsync(new LocatorClickOptions { Timeout = 5000 });
                    await _page.WaitForTimeoutAsync(300);
                }
            }

            //3.1 Campo local do estabelecimento já é Brasil por default. Nenhuma ação aqui

            // 4. Tomador/Adquirente -> CPF/CNPJ do paciente e aguarda busca automática ao sair do campo.
            var campoCpfTomador = _page.Locator("#Tomador_Inscricao");
            await campoCpfTomador.FillAsync(cpfPaciente);
            await campoCpfTomador.PressAsync("Tab");
            await AguardarPreencherCampoAsync("#Tomador_Nome", 3000);

            // 5. Telefone e E-mail do paciente, quando informados.
            if (!string.IsNullOrWhiteSpace(telefone))
            {
                await _page.Locator("#Tomador_Telefone").FillAsync(telefone.Trim());
            }

            if (!string.IsNullOrWhiteSpace(email))
            {
                await _page.Locator("#Tomador_Email").FillAsync(email.Trim());
            }

            // 6. Checkbox "Informar endereço" -> abre painel, preenche CEP, aguarda 1s e preenche número/complemento.
            var informarEndereco = !string.IsNullOrWhiteSpace(cep)
                || !string.IsNullOrWhiteSpace(numeroLogradouro)
                || !string.IsNullOrWhiteSpace(complemento);

            if (informarEndereco)
            {
                var chkEndereco = _page.Locator("#Tomador_InformarEndereco").First;
                if (!await chkEndereco.IsCheckedAsync())
                {
                    var labelEndereco = _page.Locator("label").Filter(new() { Has = chkEndereco }).First;
                    await labelEndereco.ClickAsync(new LocatorClickOptions { Timeout = 5000 });
                }

                if (!string.IsNullOrWhiteSpace(cep))
                {
                    var campoCep = _page.Locator("#Tomador_EnderecoNacional_CEP");
                    await campoCep.FillAsync(cep.Trim());
                    await campoCep.PressAsync("Tab");
                    await AguardarPreencherCampoAsync("#Tomador_EnderecoNacional_NomeMunicipio", 3000);


                    if (!string.IsNullOrWhiteSpace(numeroLogradouro))
                    {
                        await _page.Locator("#Tomador_EnderecoNacional_Numero").FillAsync(numeroLogradouro.Trim());
                    }

                    if (!string.IsNullOrWhiteSpace(complemento))
                    {
                        await _page.Locator("#Tomador_EnderecoNacional_Complemento").FillAsync(complemento.Trim());
                    }

                }
            }
            var modalLoading = _page.Locator("#modalLoading").First;
            try
            {
                await modalLoading.WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Hidden,
                    Timeout = 30000
                });
            }
            catch (TimeoutException)
            {
                // Fallback para quando o portal deixa o modalLoading travado visualmente após a resposta.
                await _page.EvaluateAsync(@"() => {
        const loading = document.querySelector('#modalLoading');
        if (loading) {
            loading.style.display = 'none';
        }
    }");
            }

            // 7. Destinatário do Serviço -> O destinatário é o próprio adquirente? Sim (value="1").
            var radioDestinatarioAdquirenteSim = _page.Locator("input[name='DestinatarioEhOAdquirente'][value='1']").First;

            if (!await radioDestinatarioAdquirenteSim.IsCheckedAsync())
            {
                var labelDestinatarioSim = _page.Locator("label").Filter(new() { Has = radioDestinatarioAdquirenteSim }).First;
                await labelDestinatarioSim.ScrollIntoViewIfNeededAsync();
                await labelDestinatarioSim.ClickAsync(new LocatorClickOptions { Timeout = 10000 });

                if (!await radioDestinatarioAdquirenteSim.IsCheckedAsync())
                {
                    await radioDestinatarioAdquirenteSim.EvaluateAsync(@"(el) => {
            el.checked = true;
            el.dispatchEvent(new Event('change', { bubbles: true }));
            el.dispatchEvent(new Event('click', { bubbles: true }));
        }");
                }
            }

            //8.Avançar para a próxima etapa(Serviço).
            await _page.Locator("#btnAvancar").ClickAsync(new LocatorClickOptions { Timeout = 20000 });
            await _page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 30000 });

        }

        //Preenche os campos da página "Serviço" (/EmissorNacional/DPS/Servico) no portal
        /// e avança para a próxima etapa.
        public async Task PreencherServicosAsync(string municipioPrestacao = "Chapecó", string codTribNacional = "041601", bool imunidade = false, string itemNBS = "123019800", string codigoOperacao = "030101", string descricaoServico = "Serviços de Psicologia/Consultas Psicológicas")
        {
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            //Campo Município
            var select2Municipio = _page.Locator("[aria-labelledby='select2-LocalPrestacao_CodigoMunicipioPrestacao-container']");
            await select2Municipio.ClickAsync(new LocatorClickOptions { Timeout = 20000 });

            var buscaSelect2 = _page.Locator(".select2-container--open .select2-search__field");
            await buscaSelect2.FillAsync(municipioPrestacao);
            await _page.WaitForTimeoutAsync(800);
            await buscaSelect2.PressAsync("Enter");

            //Campo Código de Tributacao Nacional
            var selectTribNacional = _page.Locator("#ServicoPrestado_CodigoTributacaoNacional");
            await selectTribNacional.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached, Timeout = 20000 });

            var select2TribNacional = _page.Locator("[aria-labelledby='select2-ServicoPrestado_CodigoTributacaoNacional-container']");
            await select2TribNacional.ClickAsync(new LocatorClickOptions { Timeout = 20000 });

            await buscaSelect2.FillAsync(codTribNacional);
            await _page.WaitForTimeoutAsync(1000);
            await buscaSelect2.PressAsync("Enter");

            //Radio button Imunidade/Exportação/Não ISSQN?
            var modalLoading = _page!.Locator("#modalLoading").First;
            try
            {
                await modalLoading.WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Hidden,
                    Timeout = 15000
                });
            }
            catch (TimeoutException)
            {
                // Garante que um overlay visual eventualmente preso não bloqueie o clique no label.
                await _page.EvaluateAsync(@"() => {
                    const loading = document.querySelector('#modalLoading');
                    if (loading) {loading.style.display = 'none';}}"
                    );
            }

            var valorNaoIncidencia = imunidade ? "1" : "0";
            var radioNaoIncidencia = _page.Locator(
                $"input[name='ServicoPrestado.HaExportacaoImunidadeNaoIncidencia'][value='{valorNaoIncidencia}']").First;

            if (!await radioNaoIncidencia.IsCheckedAsync())
            {
                var labelNaoIncidencia = _page.Locator("label").Filter(new() { Has = radioNaoIncidencia }).First;
                await labelNaoIncidencia.ScrollIntoViewIfNeededAsync();
                await labelNaoIncidencia.ClickAsync(new LocatorClickOptions { Timeout = 10000 });

                if (!await radioNaoIncidencia.IsCheckedAsync())
                {
                    await radioNaoIncidencia.EvaluateAsync(@"(el) => {
                        el.checked = true;
                        el.dispatchEvent(new Event('change', { bubbles: true }));
                        el.dispatchEvent(new Event('click', { bubbles: true }));
                        }");
                }
            }

            // Seleciona o item NBS
            var selectNbs = _page!.Locator("#ServicoPrestado_CodigoNBS").First;
            await selectNbs.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Attached,
                Timeout = 20000
            });

            await selectNbs.SelectOptionAsync(itemNBS, new LocatorSelectOptionOptions { Force = true });
            await selectNbs.EvaluateAsync(@"el => {
                el.dispatchEvent(new Event('change', { bubbles: true }));
                if (window.jQuery) {
                    window.jQuery(el).trigger('change').trigger('chosen:updated');
                }
            }");

            //Código Indicador da Operação
            if (!string.IsNullOrWhiteSpace(codigoOperacao))
            {
                // Aguarda brevemente o carregamento das opções após a seleção da tributação/NBS.
                await _page!.WaitForTimeoutAsync(600);

                var chosenIndOp = _page.Locator("#ServicoPrestado_CodigoIndOp_chosen").First;
                await chosenIndOp.ScrollIntoViewIfNeededAsync();
                await chosenIndOp.ClickAsync(new LocatorClickOptions { Timeout = 10000 });
                await _page.WaitForTimeoutAsync(300);

                await _page.Keyboard.TypeAsync(codigoOperacao, new KeyboardTypeOptions { Delay = 60 });
                await _page.WaitForTimeoutAsync(400);

                var itemListaChosen = chosenIndOp.Locator($".chosen-results li.active-result:has-text('{codigoOperacao}')").First;
                if (await itemListaChosen.CountAsync() > 0)
                {
                    await itemListaChosen.ClickAsync(new LocatorClickOptions { Timeout = 5000 });
                }
                else
                {
                    await _page.Keyboard.PressAsync("Enter");
                }
            }


            // Descrição do serviço
            var campoDescricao = _page.Locator("#ServicoPrestado_Descricao");
            await campoDescricao.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20000 });
            await campoDescricao.FillAsync(descricaoServico);

            // Botão avançar
            await _page.Locator("form.formdps button[type='submit']").ClickAsync(new LocatorClickOptions { Timeout = 20000 });
            await _page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 30000 });

        }

        //Preenche os campos da página Valores
        public async Task PreencherValoresAsync(decimal valorServico, string regimeEspecial = "5",
            string situacaoPisCofins = "0", string tipoRetencaoPisCofins = "0", string codigoCstIbsCbs = "200", string codigoClassTribIbsCbs = "200029")
        {
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            await _page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

            async Task AguardarLoadingAsync()
            {
                var modalLoading = _page.Locator("#modalLoading").First;
                try
                {
                    await modalLoading.WaitForAsync(new LocatorWaitForOptions
                    {
                        State = WaitForSelectorState.Hidden,
                        Timeout = 15000
                    });
                }
                catch (TimeoutException)
                {
                    await _page.EvaluateAsync(@"() => {
                const loading = document.querySelector('#modalLoading');
                if (loading) {
                    loading.style.display = 'none';
                }
            }");
                }
            }

            async Task SelecionarChosenAsync(string seletorSelect, string valor)
            {
                var select = _page.Locator(seletorSelect).First;
                await select.WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Attached,
                    Timeout = 20000
                });

                await select.SelectOptionAsync(valor, new LocatorSelectOptionOptions { Force = true });
                await select.EvaluateAsync(@"el => {
            el.dispatchEvent(new Event('change', { bubbles: true }));
            if (window.jQuery) {
                window.jQuery(el).trigger('change').trigger('chosen:updated');
            }
        }");
            }

            async Task MarcarRadioPorLabelAsync(string seletorRadio)
            {
                var radio = _page.Locator(seletorRadio).First;
                if (await radio.CountAsync() == 0)
                {
                    return;
                }

                if (!await radio.IsCheckedAsync() && !await radio.IsDisabledAsync())
                {
                    var label = _page.Locator("label").Filter(new() { Has = radio }).First;
                    await label.ScrollIntoViewIfNeededAsync();
                    await label.ClickAsync(new LocatorClickOptions { Timeout = 10000 });

                    if (!await radio.IsCheckedAsync())
                    {
                        await radio.EvaluateAsync(@"(el) => {
                            el.checked = true;
                            el.dispatchEvent(new Event('change', { bubbles: true }));
                            el.dispatchEvent(new Event('click', { bubbles: true }));
                        }");
                    }
                }
            }

            await AguardarLoadingAsync();

            // Preenche o valor da consulta
            var campoValorServico = _page.Locator("#Valores_ValorServico").First;
            await campoValorServico.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 20000
            });
            await campoValorServico.ClickAsync();
            await campoValorServico.FillAsync(valorServico.ToString("N2"));
            await campoValorServico.PressAsync("Tab");
            await AguardarLoadingAsync();

            //Escolhe Profissional Autônomo = "5").
            if (!string.IsNullOrWhiteSpace(regimeEspecial))
            {
                await SelecionarChosenAsync("#ISSQN_RegimeEspecial", regimeEspecial);
                await AguardarLoadingAsync();
            }

            // Garante "Não" (value="0") para suspensão, retenção e benefício municipal quando habilitados.
            await MarcarRadioPorLabelAsync("input[name='ISSQN.HaSuspensao'][value='0']");
            await MarcarRadioPorLabelAsync("input[name='ISSQN.HaRetencao'][value='0']");
            await MarcarRadioPorLabelAsync("input[name='ISSQN.HaBeneficioMunicipal'][value='0']");

            // Situacao PIS/COFINS 
            if (!string.IsNullOrWhiteSpace(situacaoPisCofins))
            {
                await SelecionarChosenAsync("#TributacaoFederal_PISCofins_SituacaoTributaria", situacaoPisCofins);
                await _page.WaitForTimeoutAsync(400);
            }

            if (!string.IsNullOrWhiteSpace(tipoRetencaoPisCofins))
            {
                await SelecionarChosenAsync("#TributacaoFederal_PISCofins_TipoRetencao", tipoRetencaoPisCofins);
            }

            // IBS/CBS -> CST ("200") e Classificação Tributária ("200029").
            if (!string.IsNullOrWhiteSpace(codigoCstIbsCbs))
            {
                await SelecionarChosenAsync("#ValorTributos_CodigoSituacaoTributaria", codigoCstIbsCbs);
                await _page.WaitForTimeoutAsync(400);
            }

            if (!string.IsNullOrWhiteSpace(codigoClassTribIbsCbs))
            {
                var selectClassTrib = _page!.Locator("#ValorTributos_CodigoClassificacaoTributaria").First;
                var opcaoClassTrib = _page.Locator(
                    $"#ValorTributos_CodigoClassificacaoTributaria option[value='{codigoClassTribIbsCbs}']").First;

                // Aguarda até 10s caso as opções sejam carregadas/filtradas após a escolha do CST.
                try
                {
                    await opcaoClassTrib.WaitForAsync(new LocatorWaitForOptions
                    {
                        State = WaitForSelectorState.Attached,
                        Timeout = 10000
                    });
                }
                catch (TimeoutException)
                {
                    // Segue para tentar selecionar caso já esteja presente ou via fallback do Chosen.
                }

                await AguardarLoadingAsync();
                await SelecionarChosenAsync("#ValorTributos_CodigoClassificacaoTributaria", codigoClassTribIbsCbs);

                // Garante que o texto visível do Chosen reflita a opção selecionada caso o evento demore.
                var valorAtual = await selectClassTrib.InputValueAsync();
                if (!string.Equals(valorAtual, codigoClassTribIbsCbs, StringComparison.OrdinalIgnoreCase))
                {
                    var chosenClassTrib = _page.Locator("#ValorTributos_CodigoClassificacaoTributaria_chosen").First;
                    await chosenClassTrib.ScrollIntoViewIfNeededAsync();
                    await chosenClassTrib.ClickAsync(new LocatorClickOptions { Timeout = 10000 });
                    await _page.WaitForTimeoutAsync(250);

                    var itemResultado = _page.Locator(
                        $"#ValorTributos_CodigoClassificacaoTributaria_chosen .chosen-results li.active-result[data-option-array-index], " +
                        $"#ValorTributos_CodigoClassificacaoTributaria_chosen .chosen-results li.active-result:has-text('{codigoClassTribIbsCbs}')").First;

                    if (await itemResultado.CountAsync() > 0)
                    {
                        await itemResultado.ClickAsync(new LocatorClickOptions { Timeout = 5000 });
                    }
                }
            }

            // 5. Valor aproximado dos tributos Federal, Estadual e Municipal = 0,00.
            await MarcarRadioPorLabelAsync("input[name='ValorTributos.TipoValorTributos'][value='1']");

            foreach (var idTributo in new[]
            {
                "#ValorTributos_ValorTotalFederal",
                "#ValorTributos_ValorTotalEstadual",
                "#ValorTributos_ValorTotalMunicipal"
            })
            {
                var campoTributo = _page.Locator(idTributo).First;
                if (await campoTributo.CountAsync() > 0 && await campoTributo.IsVisibleAsync())
                {
                    await campoTributo.FillAsync("0,00");
                }
            }
            await _page.Locator("form.formdps button[type='submit']").ClickAsync(new LocatorClickOptions { Timeout = 20000 });
            await _page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 30000 });
        }

        //Confere os dados críticos exibidos na tela de revisão("Emitir NFS-e")
        //incluindo o Código de Tributação Nacional — antes de clicar em #btnProsseguir,
        //bloqueando a emissão caso algum dado esperado apresente divergência.

        public async Task ConfirmarEmissaoNfseAsync(
            string? cpfTomadorEsperado = null, decimal? valorServicoEsperado = null, DateOnly? dataCompetenciaEsperada = null, string? codigoTributacaoNacionalEsperado = "041601", string? codigoCstIbsCbsEsperado = "200", string? codigoClassTribIbsCbsEsperado = "200029", string? itemNbsEsperado = "123019800", string? codigoIndicadorOperacaoEsperado = "030101")
        {
            if (_page is null)
            {
                throw new InvalidOperationException("O navegador não foi iniciado.");
            }

            await _page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);

            // Lê todo o texto visível da tela de revisão para conferir os campos preenchidos.
            var textoResumo = await _page.Locator("#main-content").InnerTextAsync();

            // Extrai apenas os dígitos do resumo 
            var digitosResumo = new string(textoResumo.Where(char.IsDigit).ToArray());

            // Acumula todas as divergências encontradas 
            var divergencias = new List<string>();

            // 1. CPF do tomador.
            if (!string.IsNullOrWhiteSpace(cpfTomadorEsperado))
            {
                var cpfLimpo = new string(cpfTomadorEsperado.Where(char.IsDigit).ToArray());
                if (!string.IsNullOrWhiteSpace(cpfLimpo) && !digitosResumo.Contains(cpfLimpo))
                {
                    divergencias.Add($"CPF do tomador esperado '{cpfTomadorEsperado}' não encontrado.");
                }
            }

            // 2. Valor da operação.
            if (valorServicoEsperado.HasValue && valorServicoEsperado.Value > 0m)
            {
                var valorFormatado = valorServicoEsperado.Value.ToString("N2");
                if (!textoResumo.Contains(valorFormatado, StringComparison.OrdinalIgnoreCase))
                {
                    divergencias.Add($"Valor da operação esperado 'R$ {valorFormatado}' não encontrado.");
                }
            }

            // 3. Data de competência.
            if (dataCompetenciaEsperada.HasValue)
            {
                var dataEsperada = dataCompetenciaEsperada.Value.ToString("dd/MM/yyyy");
                var dataComPontos = dataCompetenciaEsperada.Value.ToString("dd.MM.yyyy");

                if (!textoResumo.Contains(dataEsperada, StringComparison.OrdinalIgnoreCase) &&
                    !textoResumo.Contains(dataComPontos, StringComparison.OrdinalIgnoreCase))
                {
                    divergencias.Add($"Data de competência '{dataEsperada}' não encontrada.");
                }
            }

            // 4. Código de Tributação Nacional (compara apenas dígitos para aceitar "041601" ou "04.16.01").
            if (!string.IsNullOrWhiteSpace(codigoTributacaoNacionalEsperado))
            {
                var codTribLimpo = new string(codigoTributacaoNacionalEsperado.Where(char.IsDigit).ToArray());
                if (!string.IsNullOrWhiteSpace(codTribLimpo) && !digitosResumo.Contains(codTribLimpo))
                {
                    divergencias.Add($"Código de Tributação Nacional '{codigoTributacaoNacionalEsperado}' não encontrado.");
                }
            }

            // 5. Código de Situação Tributária (IBS/CBS).
            if (!string.IsNullOrWhiteSpace(codigoCstIbsCbsEsperado))
            {
                if (!textoResumo.Contains(codigoCstIbsCbsEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    divergencias.Add($"Código de Situação Tributária '{codigoCstIbsCbsEsperado}' não encontrado.");
                }
            }

            // 6. Código de Classificação Tributária (IBS/CBS).
            if (!string.IsNullOrWhiteSpace(codigoClassTribIbsCbsEsperado))
            {
                if (!textoResumo.Contains(codigoClassTribIbsCbsEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    divergencias.Add($"Código de Classificação Tributária '{codigoClassTribIbsCbsEsperado}' não encontrado.");
                }
            }

            // 7. Item da NBS correspondente ao serviço prestado.
            if (!string.IsNullOrWhiteSpace(itemNbsEsperado))
            {
                if (!textoResumo.Contains(itemNbsEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    divergencias.Add($"Item da NBS '{itemNbsEsperado}' não encontrado.");
                }
            }

            // 8. Código indicador da operação.
            if (!string.IsNullOrWhiteSpace(codigoIndicadorOperacaoEsperado))
            {
                if (!textoResumo.Contains(codigoIndicadorOperacaoEsperado.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    divergencias.Add($"Código indicador da operação '{codigoIndicadorOperacaoEsperado}' não encontrado.");
                }
            }

            // Bloqueia o clique em "Emitir NFS-e" caso algum dos campos conferidos apresente divergência.
            if (divergencias.Count > 0)
            {
                throw new InvalidOperationException(
                    "Conferência na tela Emitir NFS-e falhou: " + string.Join(" | ", divergencias));
            }


            // Clica no botão "Emitir NFS-e" (#btnProsseguir) e aguarda o carregamento pós-emissão.
            var botaoEmitir = _page.Locator("#btnProsseguir").First;
            await botaoEmitir.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 20000
            });

            await botaoEmitir.ClickAsync(new LocatorClickOptions { Timeout = 20000 });
            await _page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 30000 });
        }


    }
        #endregion
}






