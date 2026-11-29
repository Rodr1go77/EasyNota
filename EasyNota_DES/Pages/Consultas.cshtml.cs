using EasyNota_DES.Models;
using EasyNota_DES.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace EasyNota_DES.Pages
{

    //PageModel responsável pelo registro e listagem de consultas
    //vinculadas aos pacientes na jornada da profissional de saúde.
    public class ConsultasModel : PageModel
    {
        private readonly ConsultaService _consultaService;
        private readonly PacienteService _pacienteService;


        public ConsultasModel(ConsultaService consultaService, PacienteService pacienteService)
        {
            _consultaService = consultaService;
            _pacienteService = pacienteService;
        }

        public List<Consulta> Consultas { get; set; } = [];

        public List<Paciente> Pacientes { get; set; } = [];
        public string? CpfSessao { get; set; }
        [TempData]
        public string? MensagemStatus { get; set; }
        [BindProperty]
        public string PacienteId { get; set; } = string.Empty;

        [BindProperty]
        public DateOnly? DataConsulta { get; set; }

        [BindProperty]
        public decimal Valor { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {
            var autenticado = HttpContext.Session.GetString(LoginModel.SessaoAutenticadoKey);
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);

            if (autenticado != "true" || string.IsNullOrWhiteSpace(cpfSessao))
            {
                return RedirectToPage("/Login");
            }

            CpfSessao = cpfSessao;
            Pacientes = await _pacienteService.ObterTodosPacientesAsync();
            Consultas = await _consultaService.ObterTodasConsultasAsync();
            return Page();


        }

        public async Task<IActionResult> OnPostAsync()
        {
            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);
            if (string.IsNullOrWhiteSpace(cpfSessao))
            {
                return RedirectToPage("/Login");

            }

            /// Cria a entidade Consulta com status inicial "Pendente" até confirmação de pagamento.
            try
            {
                var resultado = await _consultaService.RegistrarConsultaAsync(PacienteId, DataConsulta, Valor);

                MensagemStatus = resultado.Mensagem;

            }
            catch (Exception erro)
            {
                MensagemStatus = $"Falha ao registrar consulta: {erro.Message}";
            }

            return RedirectToPage();

        }
    }

}