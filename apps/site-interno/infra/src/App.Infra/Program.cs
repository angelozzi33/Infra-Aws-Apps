using Amazon.CDK;
using Marutech.InfraAws.Cdk;
using Marutech.InfraAws.Cdk.Padroes;

namespace App.Infra
{
    /// <summary>
    /// Infraestrutura da aplicação. NÃO crie recursos AWS soltos aqui: use os padrões da biblioteca
    /// Marutech.InfraAws.Cdk. Os dados de governança vêm do app.json (gerado pelo Portal Infra-Aws).
    ///
    ///   cdk synth  -c ambiente=sandbox     (valida tudo: tags, cdk-nag, regras da plataforma)
    ///   cdk deploy -c ambiente=sandbox     (só no sandbox; dev/prod apenas pelo pipeline)
    /// </summary>
    internal static class Program
    {
        public static void Main()
        {
            var app = new Amazon.CDK.App();
            Plataforma.AplicarGuardrails(app);

            var config = ConfiguracaoApp.CarregarArquivo("../app.json");
            config.EmailAlerta = app.Node.TryGetContext("emailAlerta") as string;
            var ambiente = ConfiguracaoApp.LerAmbiente(app.Node.TryGetContext("ambiente") as string);

            var pilha = new PilhaAppInterna(app, $"infra-aws-{config.Nome}-{ambiente.ToString().ToLowerInvariant()}", new PilhaAppInternaProps
            {
                Configuracao = config,
                Ambiente = ambiente,
                Env = new Environment { Region = "us-east-1" }
            });

            // Este modelo só traz o AppWebDados. Pedido de outro padrão nasce assim, com login e banco,
            // e o aviso aparece em todo synth e diff até alguém da Plataforma decidir a adaptação.
            // SiteInterno sozinho não tem login: a página fica aberta a quem tiver o endereço.
            if (config.Padrao != PadraoApp.AppWebDados)
                Annotations.Of(pilha).AddWarningV2("infra-aws:padrao-diferente",
                    $"O app.json pede o padrão {config.Padrao}, mas o modelo implanta AppWebDados (site com login, API e banco). Fale com a Plataforma para adaptar.");

            new AppWebDados(pilha, "App", new AppWebDadosProps
            {
                PastaFrontend = "../frontend",
                PastaBackend = "../backend/src/App.Backend",
                Handler = "App.Backend::App.Backend.Funcao::Handler"
            });

            app.Synth();
        }
    }
}
