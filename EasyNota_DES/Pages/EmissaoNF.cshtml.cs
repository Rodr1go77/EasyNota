using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using EasyNota_DES.Models;
using EasyNota_DES.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyNota_DES.Pages
{
    /// PageModel da tela de emissão e organização de notas fiscais, responsável por validar
    /// a sessão ativa da utilizadora, garantir o login no portal via Playwright e acionar o
    /// registo e organização do PDF da nota fiscal.

    public class EmissaoNFModel : PageModel
    {
        private readonly EmissaoNFPlaywright _emissaoPlaywright;
        private readonly NotaFiscalService _notaFiscalService;
        private readonly OrganizadorNFsService _organizadorNFsService;
        private readonly PagamentoService _pagamentoService;
        private readonly IConfiguration _configuration;

        public EmissaoNFModel(
            EmissaoNFPlaywright emissaoNFPlaywright,
            NotaFiscalService notaFiscalService,
            OrganizadorNFsService organizadorNFsService,
            PagamentoService pagamentoService,
            IConfiguration configuration
            )
        {
            _emissaoPlaywright = emissaoNFPlaywright;
            _notaFiscalService = notaFiscalService;
            _organizadorNFsService = organizadorNFsService;
            _pagamentoService = pagamentoService;
            _configuration = configuration;

        }

        public List<NotaFiscal> NotasFiscais { get; set; } = [];
        public List<Pagamento> PagamentosDisponiveis { get; set; } = [];

        public string? CpfSessao { get; set; }

        [TempData]
        public string? MensagemStatus { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {

            var autenticado = HttpContext.Session.GetString(LoginModel.SessaoAutenticadoKey);
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);

            if (autenticado != "true" || string.IsNullOrWhiteSpace(cpfSessao))
            {
                return RedirectToPage("/Login");
            }

            CpfSessao = cpfSessao;
            NotasFiscais = await _notaFiscalService.ObterTodasNFAsync();

            var todosPagamentos = await _pagamentoService.ObterTodosPagamentosAsync();
            PagamentosDisponiveis = todosPagamentos
                .Where(p => p.Consultas.Any(c => string.Equals(c.Status, "Paga", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            return Page();

        }


        public async Task<IActionResult> OnPostConcluirEmissaoAsync(
            List<string> pagamentosIdsSelecionados, string? seletorNumNota = null, DateOnly? dataEmissao = null)
        {
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);
            var senhaSessao = HttpContext.Session.GetString(LoginModel.SessaoSenhaKey);

            if (string.IsNullOrWhiteSpace(cpfSessao) || string.IsNullOrWhiteSpace(senhaSessao))
            {
                return RedirectToPage("/Login");
            }

            var idsValidos = (pagamentosIdsSelecionados ?? [])
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct()
                .ToList();

            if (idsValidos.Count == 0)
            {
                MensagemStatus = "Erro: Selecione ao menos um pagamento para concluir a emissão da nota fiscal.";
                return RedirectToPage();
            }

            var urlLoginPortal = _configuration["PortalNfse:UrlLogin"]
                ?? "https://www.nfse.gov.br/EmissorNacional/Login";

            var seletorEfetivo = !string.IsNullOrWhiteSpace(seletorNumNota)
                ? seletorNumNota.Trim()
                : (_configuration["PortalNfse:SeletorNumeroNota"] ?? "span.form-control-static.texto");

            var resultadosLote = new List<string>();
            var totalSucessos = 0;

            try
            {
                await _emissaoPlaywright.GarantirLoginSessaoAsync(urlLoginPortal, cpfSessao, senhaSessao);

                foreach (var pagamentoId in idsValidos)
                {
                    var pagamentoAtual = PagamentosDisponiveis.FirstOrDefault(p => p.Id == pagamentoId)
                    ?? (await _pagamentoService.ObterTodosPagamentosAsync()).FirstOrDefault(p => p.Id == pagamentoId);

                    var consultaReferencia = pagamentoAtual?.Consultas.FirstOrDefault();
                    var paciente = consultaReferencia?.Paciente;

                    if (paciente is not null && consultaReferencia is not null)
                    {
                        var dataConsulta = dataEmissao
                            ?? consultaReferencia.DataConsulta
                            ?? DateOnly.FromDateTime(DateTime.Today);

                        var valorOperacao = pagamentoAtual?.ValorTotal > 0m
                            ? pagamentoAtual.ValorTotal
                            : consultaReferencia.Valor;

                        await _emissaoPlaywright.AbriNovaNFCompletaAsync();
                        await _emissaoPlaywright.PreencherPessoasAsync(
                            cpfPaciente: paciente.Cpf,
                            dataConsulta: dataConsulta,
                            telefone: paciente.Telefone,
                            email: paciente.Email,
                            cep: paciente.Cep,
                            numeroLogradouro: paciente.NumeroLogradouro,
                            complemento: paciente.Complemento);

                        await _emissaoPlaywright.PreencherServicosAsync();
                        await _emissaoPlaywright.PreencherValoresAsync(valorServico: valorOperacao);

                        await _emissaoPlaywright.ConfirmarEmissaoNfseAsync(
                            cpfTomadorEsperado: paciente.Cpf,
                            valorServicoEsperado: valorOperacao,
                            dataCompetenciaEsperada: dataConsulta);
                    }


                    var caminhoTempPdf = Path.Combine(
                        Path.GetTempPath(),
                        "EasyNota",
                        $"temp_nfse_{Guid.NewGuid():N}.pdf");

                    var dataEmissaoEfetiva = dataEmissao ?? consultaReferencia?.DataConsulta;

                    var resultado = await _emissaoPlaywright.RegistrarOrganizarNFAsync(
                        pagamentoId,
                        dataEmissaoEfetiva,
                        seletorEfetivo,
                        caminhoTempPdf,
                        _notaFiscalService,
                        _organizadorNFsService,
                        moverArquivoTemp: true);

                    if (resultado.Sucesso)
                    {
                        totalSucessos++;
                        resultadosLote.Add($"[{pagamentoId}] Concluído ({resultado.CaminhoFinalPdf})");

                    }
                    else
                    {
                        resultadosLote.Add($"[{pagamentoId}] Falha ({resultado.Mensagem})");
                    }

                }
                MensagemStatus = totalSucessos == idsValidos.Count
                        ? $"Emissão concluída para {totalSucessos} pagamento(s). {string.Join(" | ", resultadosLote)}"
                        : $"Atenção: {totalSucessos} de {idsValidos.Count} emitida(s). {string.Join(" | ", resultadosLote)}";
            }
            catch (Exception erro)
            {
                // Captura falhas inesperadas de navegação/automação e exibe alerta amigável na tela.
                MensagemStatus = $"Falha durante o processamento em sequência: {erro.Message}";
            }
            return RedirectToPage();
        }

        public IActionResult OnPostSair()
        {
            HttpContext.Session.Clear();

            return RedirectToPage("/Login");
        }


    }
}
