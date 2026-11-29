using System;
using System.Collections.Generic;
using System.IO;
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
        private readonly IConfiguration _configuration;

        public EmissaoNFModel(
            EmissaoNFPlaywright emissaoNFPlaywright,
            NotaFiscalService notaFiscalService,
            OrganizadorNFsService organizadorNFsService,
            IConfiguration configuration
            )
        {
            _emissaoPlaywright = emissaoNFPlaywright;
            _notaFiscalService = notaFiscalService;
            _organizadorNFsService = organizadorNFsService;
            _configuration = configuration;

        }

        public List<NotaFiscal> NotasFiscais { get; set; } = [];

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
            return Page();

        }


        public async Task<IActionResult> OnPostConcluirEmissaoAsync(string pagamentoId, string? seletorNumNota, DateOnly? dataEmissao = null)
        {
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);
            var senhaSessao = HttpContext.Session.GetString(LoginModel.SessaoSenhaKey);

            if (string.IsNullOrWhiteSpace(cpfSessao) || string.IsNullOrWhiteSpace(senhaSessao))
            {
                return RedirectToPage("/Login");
            }

            var urlLoginPortal = _configuration["PortalNfse:UrlLogin"]
                ?? "https://www.nfse.gov.br/EmissorNacional/Login";

            var seletorEfetivo = !string.IsNullOrWhiteSpace(seletorNumNota)
                ? seletorNumNota.Trim()
                : (_configuration["PortalNfse:SeletorNumeroNota"] ?? "span.form-control-static.texto");

            try
            {

                await _emissaoPlaywright.GarantirLoginSessaoAsync(urlLoginPortal, cpfSessao, senhaSessao);

                var caminhoTempPdf = Path.Combine(
                    Path.GetTempPath(),
                    "EasyNota",
                    $"temp_nfse_{Guid.NewGuid():N}.pdf");

                var resultado = await _emissaoPlaywright.RegistrarOrganizarNFAsync(
                    pagamentoId,
                    dataEmissao,
                    seletorEfetivo,
                    caminhoTempPdf,
                    _notaFiscalService,
                    _organizadorNFsService,
                    moverArquivoTemp: true);

                MensagemStatus = resultado.Sucesso
                    ? $"{resultado.Mensagem} Pasta: {resultado.CaminhoFinalPdf}"
                    : resultado.Mensagem;

            }
            catch (Exception erro)
            {
                MensagemStatus = $"Falha ao concluir emissão/organização: {erro.Message}";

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
