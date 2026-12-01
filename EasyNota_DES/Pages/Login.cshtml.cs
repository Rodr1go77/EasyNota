using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EasyNota_DES.Pages
{
    /// PageModel da tela inicial de login do EasyNota, responsável por validar
    /// CPF e senha, armazenar os dados da sessão ativa para reaproveitamento
    /// no Playwright e limpar a sessão ao retornar para a tela de entrada

    public class LoginModel : PageModel
    {
        public const string SessaoCpfKey = "EasyNota.UsuarioCpf";
        public const string SessaoSenhaKey = "EasyNota.UsuarioSenha";
        public const string SessaoAutenticadoKey = "EasyNota.Autenticado";

        [BindProperty]
        [Required(ErrorMessage = "Informe o seu CPF.")]
        [Display(Name = "CPF")]
        public string Cpf { get; set; } = string.Empty;

        [BindProperty]
        [Required(ErrorMessage = "Informe a sua senha.")]
        [DataType(DataType.Password)]
        [Display(Name = "Senha")]
        public string Senha { get; set; } = string.Empty;

        public string? MensagemErro { get; set; }

        public void OnGet()
        {

        }

        public IActionResult OnPost()
        {
            if (!ModelState.IsValid)
            {
                return Page();
            }

            var cpfLimpo = new string(Cpf.Where(char.IsDigit).ToArray());
            if (cpfLimpo.Length != 11)
            {
                MensagemErro = "Informe um CPF válido com 11 dígitos.";
                return Page();
            }

            HttpContext.Session.SetString(SessaoCpfKey, cpfLimpo);
            HttpContext.Session.SetString(SessaoSenhaKey, Senha);
            HttpContext.Session.SetString(SessaoAutenticadoKey, "true");

            return RedirectToPage("/Pacientes");

        }



    }
}
