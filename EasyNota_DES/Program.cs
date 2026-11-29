using EasyNota_DES.Data;
using EasyNota_DES.Services;
using Microsoft.EntityFrameworkCore;

namespace EasyNota_DES
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);


            //Registro de Contexto e Services no container
            builder.Services.AddRazorPages();

            builder.Services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromHours(1);
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
            });


            builder.Services.AddDbContext<EasyNotaDbContext>(options => options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
            builder.Services.AddScoped<PacienteService>();
            builder.Services.AddScoped<ConsultaService>();
            builder.Services.AddScoped<PagamentoService>();
            builder.Services.AddScoped<NotaFiscalService>();
            builder.Services.AddScoped<OrganizadorNFsService>();
            builder.Services.AddScoped<EmissaoNFPlaywright>();


            var app = builder.Build();

            // Executa o seed de dados de teste apenas quando a aplicação
            // estiver rodando no ambiente de Desenvolvimento (IsDevelopment).
            if (app.Environment.IsDevelopment())
            {
                using var scope = app.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<EasyNotaDbContext>();
                await DbSeeder.InicializarDadosTesteAsync(dbContext);
            }

            //using (var scope = app.Services.CreateScope())
            //{
            //    var dbContext = scope.ServiceProvider.GetRequiredService<EasyNotaDbContext>();
            //    await DbSeeder.InicializarDadosTesteAsync(dbContext);
            //}

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error");
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            app.UseRouting();

            app.UseSession();

            app.UseAuthorization();

            app.MapStaticAssets();
            app.MapRazorPages()
               .WithStaticAssets();

            await app.RunAsync();
        }
    }
}
