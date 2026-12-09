using EasyNota_DES.Models;
using Microsoft.EntityFrameworkCore;

namespace EasyNota_DES.Data
{

    ///// <summary>
    ///// Classe auxiliar responsável por popular o banco SQLite com dados iniciais de teste
    ///// (Paciente, Consulta paga e Pagamento elegível para emissão de NotaFiscal)
    ///// durante o desenvolvimento.
    ///// </summary>
    ///// 
    public static class DbSeeder
    {
        //public const string PacienteTesteId = "pac-teste-001";
        //public const string ConsultaTesteId = "cons-teste-001";
        //public const string PagamentoTesteId = "pag-teste-001";

        public static async Task InicializarDadosTesteAsync(EasyNotaDbContext context)
        {
            // Aplica migrações pendentes automaticamente para garantir que as tabelas existam.
            await context.Database.MigrateAsync();

            //// Evita inserir dados duplicados se o paciente de teste já estiver no banco.
            //var jaExiste = await context.Pacientes.AnyAsync(p => p.Id == PacienteTesteId);
            //if (jaExiste)
            //{
            //    return;
            //}

            //// 1. Cria um paciente de teste com dados cadastrais completos.
            //var paciente = new Paciente
            //{
            //    Id = PacienteTesteId,
            //    Nome = "Marina Almeida",
            //    Cpf = "12345678901",
            //    Telefone = "(49) 99999-0000",
            //    Email = "marina.almeida@exemplo.com",
            //    Cep = "89801000",
            //    NumeroLogradouro = "150",
            //    Complemento = "Sala 202"
            //};

            //// 2. Cria uma consulta já marcada como "Paga" (requisito para emissão da NF).
            //var consulta = new Consulta
            //{
            //    Id = ConsultaTesteId,
            //    PacienteId = paciente.Id,
            //    DataConsulta = DateOnly.FromDateTime(DateTime.Today.AddDays(-3)),
            //    Valor = 250.00m,
            //    Status = "Paga"
            //};

            //// 3. Cria um pagamento vinculado à consulta para ser usado no campo "ID do Pagamento".
            //var pagamento = new Pagamento
            //{
            //    Id = PagamentoTesteId,
            //    DataRecebimento = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)),
            //    ValorTotal = consulta.Valor,
            //    Consultas = [consulta]
            //};

            //// Vincula a consulta ao pagamento e persiste tudo no SQLite.
            //consulta.PagamentoId = pagamento.Id;

            //context.Pacientes.Add(paciente);
            //context.Consultas.Add(consulta);
            //context.Pagamentos.Add(pagamento);

            //await context.SaveChangesAsync();


        }
    }
}
