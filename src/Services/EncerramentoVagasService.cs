namespace Itajobs_API.src.Services
{
    /// <summary>
    /// Rotina de encerramento das vagas vencidas (TS06): de tempos em tempos grava
    /// "encerrada" nas vagas abertas cujo prazo passou.
    /// </summary>
    /// <remarks>
    /// A regra de prazo nao depende desta rotina: busca, detalhe e candidatura ja tratam
    /// a vaga vencida como encerrada no instante do vencimento. A rotina so deixa o status
    /// gravado igual ao efetivo. E um UPDATE condicional, entao rodar de novo, ou em
    /// varias instancias da API ao mesmo tempo, nao tem efeito duplicado.
    /// Intervalo: <c>VAGA_ENCERRAMENTO_MINUTOS</c> no itajobs.env (padrao 5).
    /// </remarks>
    public class EncerramentoVagasService : BackgroundService
    {
        private readonly IServiceScopeFactory _escopos;
        private readonly ILogger<EncerramentoVagasService> _logger;
        private readonly TimeSpan _intervalo;

        public EncerramentoVagasService(IServiceScopeFactory escopos, ILogger<EncerramentoVagasService> logger, TimeSpan intervalo)
        {
            _escopos = escopos;
            _logger = logger;
            _intervalo = intervalo;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(_intervalo);
            do
            {
                await RodarUmaVezAsync();
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }

        /// <summary>Uma passada da rotina. Erro (banco fora do ar) vira log e tenta na proxima.</summary>
        public async Task<int> RodarUmaVezAsync()
        {
            try
            {
                using var escopo = _escopos.CreateScope();
                var encerradas = await escopo.ServiceProvider.GetRequiredService<VagaService>().EncerrarVencidasAsync();
                if (encerradas > 0)
                {
                    _logger.LogInformation("{Quantidade} vaga(s) vencida(s) encerrada(s).", encerradas);
                }

                return encerradas;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Falha na rotina de encerramento de vagas.");
                return 0;
            }
        }
    }
}
