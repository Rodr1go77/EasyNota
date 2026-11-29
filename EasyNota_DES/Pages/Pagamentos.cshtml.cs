using EasyNota_DES.Models;
using EasyNota_DES.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace EasyNota_DES.Pages
{
    /// PageModel responsável pelo registo de pagamentos referentes a consultas
    /// e pela listagem dos pagamentos já confirmados na jornada da profissional de saúde.
    public class PagamentosModel : PageModel
    {
        private readonly PagamentoService _pagamentoService;
        private readonly ConsultaService _consultaService;


        public PagamentosModel(ConsultaService consultaService, PagamentoService pagamentoService)
        {
            _pagamentoService = pagamentoService;
            _consultaService = consultaService;
        }

        public List<Pagamento> Pagamentos { get; set; } = [];
        public List<Consulta> ConsultasDisponiveis { get; set; } = [];
        public string? CpfSessao { get; set; }
        [TempData]
        public string? MensagemStatus { get; set; }
        [BindProperty]
        public List<string> ConsultaIdsSelecionados { get; set; } = [];

        [BindProperty]
        public DateOnly? DataRecebimento { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {
            var autenticado = HttpContext.Session.GetString(LoginModel.SessaoAutenticadoKey);
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);

            if (autenticado != "true" || string.IsNullOrWhiteSpace(cpfSessao))
            {
                return RedirectToPage("/Login");
            }

            CpfSessao = cpfSessao;

            var todasConsultas = await _consultaService.ObterTodasConsultasAsync();


            // Filtra consultas que ainda não foram pagas nem faturadas para evitar pagamento duplicado.
            ConsultasDisponiveis = todasConsultas
                .Where(c => !string.Equals(c.Status, "Faturada", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(c.Status, "Paga", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Pagamentos = await _pagamentoService.ObterTodosPagamentosAsync();
            return Page();

        }

        public async Task<IActionResult> OnPostAsync()
        {
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);

            if (string.IsNullOrWhiteSpace(cpfSessao))
            {
                return RedirectToPage("/Login");
            }

            var idsDoForm = Request.Form["ConsultaIdsSelecionadas"]
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v!)
                .ToList();

            var idsParaProcessar = ConsultaIdsSelecionados.Count > 0
                ? ConsultaIdsSelecionados
                : idsDoForm;

            try
            {
                var resultado = await _pagamentoService.RegistrarPagamentoAsync(idsParaProcessar, DataRecebimento);
                MensagemStatus = resultado.Mensagem;
            }
            catch (Exception erro)
            {
                MensagemStatus = $"Falha ao registrar pagamento: {erro.Message}";
            }

            return RedirectToPage();
        }
    }
}
