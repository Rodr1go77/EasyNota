using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EasyNota_DES.Models;
using EasyNota_DES.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;


namespace EasyNota_DES.Pages
{
    //PageModel responsável pelo cadastro e listagem de pacientes na jornada inicial da usuária
    //antes do registro de consultas e pagamentos.

    public class PacientesModel : PageModel
    {

        private readonly PacienteService _pacienteService;

        public PacientesModel(PacienteService pacienteService)
        {
            _pacienteService = pacienteService;
        }

        public List<Paciente> Pacientes { get; set; } = [];
        public string? CpfSessao { get; set; }

        [TempData]
        public string? MensagemStatus { get; set; }

        [BindProperty]
        public Paciente NovoPaciente { get; set; } = new();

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
            return Page();




        }

        public async Task<IActionResult> OnPostAsync()
        {

            var cpfSessao = HttpContext.Session.GetString(LoginModel.SessaoCpfKey);
            if (string.IsNullOrWhiteSpace(cpfSessao))
            {
                return RedirectToPage("/Login");
            }
            
            //Para garantir um ID para o paciente caso nao seja digitado
            if (string.IsNullOrWhiteSpace(NovoPaciente.Id))
            {
                NovoPaciente.Id = $"pac-{Guid.NewGuid():N}"[..12];
            }

            try
            {
                await _pacienteService.CadastrarPacienteAsync(NovoPaciente);
                MensagemStatus = $"Paciente: '{NovoPaciente.Nome}' cadastrado com sucesso."; 

            } catch (Exception erro)
            {
                MensagemStatus = $"Falha ao cadastrar paciente: {erro.Message}";
            }

            return RedirectToPage();

        }



    }
}
