namespace Itajobs_API.Tests.Apoio
{
    /// <summary>
    /// Relogio controlado pelo teste. A API le "agora" so pelo <see cref="TimeProvider"/>,
    /// entao da para parar o tempo no instante exato do vencimento de uma vaga.
    /// </summary>
    public class RelogioFalso : TimeProvider
    {
        private DateTimeOffset _agora;

        public RelogioFalso(DateTimeOffset? inicio = null)
        {
            // Sem fracao de microssegundo: o Postgres guarda ate microssegundos.
            var agora = inicio ?? DateTimeOffset.UtcNow;
            _agora = new DateTimeOffset(agora.Ticks - agora.Ticks % 10, TimeSpan.Zero);
        }

        public DateTime AgoraUtc => _agora.UtcDateTime;

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Definir(DateTime utc) => _agora = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));

        public void Avancar(TimeSpan quanto) => _agora = _agora.Add(quanto);
    }
}
