// Teste de carga e desempenho da API ItaJobs.
//
// Simula N usuarios simultaneos usando o sistema (buscar vagas, abrir vaga, ver sessao,
// ver curriculo, ver candidaturas, fazer login), em niveis crescentes (ex.: 50, 100, 200,
// 500, 1000), ate achar o ponto em que o desempenho degrada. Mostra o andamento ao vivo
// e gera um relatorio HTML com graficos (tempo medio, p95, vazao, taxa de erro).
//
// Uso, na pasta itajobs-backend, com a API rodando:
//   dotnet run -c Release --project tests/Itajobs-Carga                 # completo (~2 min)
//   dotnet run -c Release --project tests/Itajobs-Carga -- --rapido     # demonstracao (~40 s)
// Opcoes: --alvo http://localhost:5176  --niveis 50,100,200  --segundos 20  --saida docs/testes/carga
//         --sem-login (tira o login do cenario, para comparar e achar o gargalo)  --sem-navegador
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
Console.OutputEncoding = Encoding.UTF8;

var opcoes = Opcoes.Ler(args);
using var http = new HttpClient(new SocketsHttpHandler
{
    MaxConnectionsPerServer = 100_000,
    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    ConnectTimeout = TimeSpan.FromSeconds(10)
})
{
    BaseAddress = new Uri(opcoes.Alvo),
    Timeout = TimeSpan.FromSeconds(30)
};

Escrever.Titulo($"Teste de carga ItaJobs  |  alvo {opcoes.Alvo}  |  niveis {string.Join(", ", opcoes.Niveis)} usuarios  |  {opcoes.Segundos} s por nivel");

// 1. A API precisa estar no ar.
try
{
    using var saude = await http.GetAsync("/api/saude");
    if (!saude.IsSuccessStatusCode) { Escrever.Erro($"A API respondeu {(int)saude.StatusCode} em /api/saude."); return 1; }
    Escrever.Ok("API no ar (/api/saude = 200, banco conectado).");
}
catch (Exception e)
{
    Escrever.Erro($"Nao consegui falar com a API em {opcoes.Alvo}: {e.Message}. Ela esta rodando?");
    return 1;
}

// 2. Massa de teste: um candidato com curriculo (apagado no final) e as vagas que ja existem.
var massa = await Massa.PrepararAsync(http, opcoes);
Escrever.Ok($"Massa de teste: candidato {massa.IdCandidato} (temporario), {massa.IdsVagas.Count} vagas para consultar, login {(massa.LoginHabilitado ? "incluido" : "fora (alvo nao e local)")}.");

var cenario = new Cenario(massa);
var resultados = new List<ResultadoNivel>();
var linhaDoTempo = new List<AmostraSegundo>();
var relogioGeral = Stopwatch.StartNew();

try
{
    // Aquecimento: a primeira chamada de cada rota compila e abre conexoes.
    await new Executor(http, cenario, 10, TimeSpan.FromSeconds(3), relogioGeral, null).RodarAsync();

    foreach (var usuarios in opcoes.Niveis)
    {
        Escrever.Titulo($"{usuarios} usuarios simultaneos durante {opcoes.Segundos} s");
        var executor = new Executor(http, cenario, usuarios, TimeSpan.FromSeconds(opcoes.Segundos), relogioGeral, linhaDoTempo);
        resultados.Add(await executor.RodarAsync());
        await Task.Delay(TimeSpan.FromSeconds(3)); // a API respira entre os niveis
    }
}
finally
{
    await massa.LimparAsync(http);
}

// 3. Resultado: tabela no terminal + relatorio HTML.
var analise = Analise.De(resultados);
Escrever.Titulo("Resumo");
Console.WriteLine($"  {"Usuarios",8} {"Requisicoes",12} {"Vazao (req/s)",14} {"Medio (ms)",11} {"p95 (ms)",9} {"p99 (ms)",9} {"Erros",7}");
foreach (var r in resultados)
{
    var cor = r.Usuarios == analise.NivelDegradacao ? ConsoleColor.Yellow : ConsoleColor.Gray;
    Console.ForegroundColor = cor;
    Console.WriteLine($"  {r.Usuarios,8} {r.Total,12:N0} {r.Vazao,14:N0} {r.Medio,11:N1} {r.P95,9:N1} {r.P99,9:N1} {r.TaxaErro,6:P1}");
}
Console.ResetColor();
Console.WriteLine();
foreach (var linha in analise.Conclusoes) { Console.WriteLine("  - " + linha); }

var caminho = Relatorio.Gerar(opcoes, resultados, linhaDoTempo, analise);
Escrever.Ok($"Relatorio com graficos: {caminho}");
if (opcoes.AbrirRelatorio)
{
    try { Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true }); } catch { /* sem navegador */ }
}

return 0;

// =====================================================================================

record Opcoes(string Alvo, int[] Niveis, int Segundos, string Saida, bool AbrirRelatorio, bool SemLogin)
{
    public static Opcoes Ler(string[] args)
    {
        string Valor(string nome, string padrao)
        {
            var i = Array.IndexOf(args, nome);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : padrao;
        }

        var rapido = args.Contains("--rapido");
        var niveis = Valor("--niveis", rapido ? "50,100,200" : "50,100,200,500,1000")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        return new Opcoes(
            Valor("--alvo", "http://localhost:5176").TrimEnd('/'),
            niveis,
            int.Parse(Valor("--segundos", rapido ? "10" : "20")),
            Valor("--saida", "docs/testes/carga"),
            !args.Contains("--sem-navegador"),
            args.Contains("--sem-login"));
    }
}

/// <summary>Dados usados pelo teste. O candidato e criado aqui e apagado no final.</summary>
class Massa
{
    public int IdCandidato { get; private set; }
    public string Token { get; private set; } = "";
    public string Email { get; private set; } = "";
    public const string Senha = "cargaSenha123";
    public List<int> IdsVagas { get; } = [];
    public bool LoginHabilitado { get; private set; }

    public static async Task<Massa> PrepararAsync(HttpClient http, Opcoes opcoes)
    {
        var massa = new Massa();
        var host = new Uri(opcoes.Alvo).Host;
        // O limite de 5 logins/min por IP so pode ser "espalhado" (X-Forwarded-For) quando
        // o gerador roda na mesma maquina da API: a API so confia nesse cabecalho do loopback.
        massa.LoginHabilitado = host is "localhost" or "127.0.0.1" && !opcoes.SemLogin;

        var vagas = await http.GetFromJsonAsync<JsonElement>("/api/vaga?tamanhoPagina=100");
        foreach (var v in vagas.GetProperty("itens").EnumerateArray()) { massa.IdsVagas.Add(v.GetProperty("id").GetInt32()); }

        massa.Email = $"carga.{Guid.NewGuid():N}"[..20] + "@exemplo.com";
        using var criar = await http.PostAsJsonAsync("/api/candidato", new
        {
            nome = "Usuario", sobrenome = "Carga", cpf = CpfAleatorio(), senha = Senha,
            endereco = new { cep = "88301-001", numero = "1" },
            contato = new { email = massa.Email, telefone = "47999990000" }
        });
        if (!criar.IsSuccessStatusCode) { throw new InvalidOperationException($"Nao criei o candidato de teste: {(int)criar.StatusCode} {await criar.Content.ReadAsStringAsync()}"); }
        massa.IdCandidato = (await criar.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { email = massa.Email, senha = Senha }) };
        login.Headers.Add("X-Forwarded-For", Cenario.IpAleatorio());
        using var respostaLogin = await http.SendAsync(login);
        massa.Token = (await respostaLogin.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

        using var curriculo = new HttpRequestMessage(HttpMethod.Post, "/api/curriculo") { Content = JsonContent.Create(new { idCandidato = massa.IdCandidato }) };
        curriculo.Headers.Authorization = new AuthenticationHeaderValue("Bearer", massa.Token);
        (await http.SendAsync(curriculo)).Dispose();
        return massa;
    }

    public async Task LimparAsync(HttpClient http)
    {
        using var apagar = new HttpRequestMessage(HttpMethod.Delete, $"/api/candidato/{IdCandidato}");
        apagar.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        using var resposta = await http.SendAsync(apagar);
        Escrever.Ok($"Massa de teste apagada (candidato {IdCandidato}: {(int)resposta.StatusCode}).");
    }

    static string CpfAleatorio()
    {
        var d = Enumerable.Range(0, 9).Select(_ => Random.Shared.Next(10)).ToList();
        int Digito(List<int> n) { var s = 0; for (var i = 0; i < n.Count; i++) { s += n[i] * (n.Count + 1 - i); } var r = s * 10 % 11; return r == 10 ? 0 : r; }
        d.Add(Digito(d));
        d.Add(Digito(d));
        return string.Concat(d);
    }
}

/// <summary>As acoes de um usuario e o peso de cada uma (uso tipico do site).</summary>
class Cenario
{
    public record Acao(string Nome, int Peso, Func<HttpRequestMessage> Criar);

    public List<Acao> Acoes { get; } = [];
    private readonly int _pesoTotal;

    public Cenario(Massa massa)
    {
        HttpRequestMessage Get(string rota, bool logado = false)
        {
            var r = new HttpRequestMessage(HttpMethod.Get, rota);
            if (logado) { r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", massa.Token); }
            return r;
        }

        string[] cargos = ["assist", "operador", "solda", "motorista", "auxiliar", "tecnico"];
        Acoes.Add(new("Buscar vagas", 30, () => Get($"/api/vaga?pagina={Random.Shared.Next(1, 3)}")));
        Acoes.Add(new("Filtrar vagas", 15, () => Get($"/api/vaga?cargo={cargos[Random.Shared.Next(cargos.Length)]}&tamanhoPagina=10")));
        if (massa.IdsVagas.Count > 0)
        {
            Acoes.Add(new("Detalhe da vaga", 25, () => Get($"/api/vaga/{massa.IdsVagas[Random.Shared.Next(massa.IdsVagas.Count)]}")));
        }
        Acoes.Add(new("Sessao (auth/me)", 10, () => Get("/api/auth/me", logado: true)));
        Acoes.Add(new("Ver curriculo", 10, () => Get($"/api/candidato/{massa.IdCandidato}/curriculo", logado: true)));
        Acoes.Add(new("Minhas candidaturas", 5, () => Get($"/api/candidato/{massa.IdCandidato}/candidaturas", logado: true)));
        if (massa.LoginHabilitado)
        {
            Acoes.Add(new("Login", 5, () =>
            {
                var r = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { email = massa.Email, senha = Massa.Senha }) };
                r.Headers.Add("X-Forwarded-For", IpAleatorio());
                return r;
            }));
        }

        _pesoTotal = Acoes.Sum(a => a.Peso);
    }

    public int Sortear()
    {
        var n = Random.Shared.Next(_pesoTotal);
        for (var i = 0; i < Acoes.Count; i++) { n -= Acoes[i].Peso; if (n < 0) { return i; } }
        return 0;
    }

    public static string IpAleatorio() => $"10.{Random.Shared.Next(256)}.{Random.Shared.Next(256)}.{Random.Shared.Next(1, 255)}";
}

record struct Medida(int Acao, double Ms, bool Ok);

record AmostraSegundo(double Segundo, int Usuarios, double Vazao, double P95, double Erros);

record EstatAcao(string Nome, int Total, double Medio, double P95, double TaxaErro);

record ResultadoNivel(int Usuarios, int Total, double Vazao, double Medio, double P50, double P95, double P99, double Max, double TaxaErro, List<EstatAcao> PorAcao);

/// <summary>Roda um nivel: N usuarios repetindo acoes do cenario ate acabar o tempo.</summary>
class Executor(HttpClient http, Cenario cenario, int usuarios, TimeSpan duracao, Stopwatch relogioGeral, List<AmostraSegundo>? linhaDoTempo)
{
    private readonly ConcurrentQueue<Medida> _recentes = new();
    private long _feitas;
    private long _erros;

    public async Task<ResultadoNivel> RodarAsync()
    {
        var fim = DateTime.UtcNow + duracao;
        var porUsuario = new List<Medida>[usuarios];
        var inicio = Stopwatch.StartNew();
        using var cancelar = new CancellationTokenSource();
        var painel = linhaDoTempo is null ? Task.CompletedTask : PainelAoVivoAsync(cancelar.Token);

        var tarefas = Enumerable.Range(0, usuarios).Select(u => Task.Run(async () =>
        {
            var medidas = porUsuario[u] = new List<Medida>(1024);
            await Task.Delay(Random.Shared.Next(0, 1000)); // chegam ao longo do primeiro segundo, nao todos no mesmo tique
            while (DateTime.UtcNow < fim)
            {
                var acao = cenario.Sortear();
                var t = Stopwatch.GetTimestamp();
                bool ok;
                try
                {
                    using var requisicao = cenario.Acoes[acao].Criar();
                    using var resposta = await http.SendAsync(requisicao, HttpCompletionOption.ResponseContentRead);
                    ok = resposta.IsSuccessStatusCode;
                }
                catch
                {
                    ok = false;
                }

                var ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                var m = new Medida(acao, ms, ok);
                medidas.Add(m);
                _recentes.Enqueue(m);
                Interlocked.Increment(ref _feitas);
                if (!ok) { Interlocked.Increment(ref _erros); }
            }
        })).ToArray();

        await Task.WhenAll(tarefas);
        var segundos = inicio.Elapsed.TotalSeconds;
        cancelar.Cancel();
        await painel;

        var todas = porUsuario.Where(l => l is not null).SelectMany(l => l).ToList();
        var tempos = todas.Select(m => m.Ms).OrderBy(x => x).ToArray();
        var porAcao = todas.GroupBy(m => m.Acao).OrderBy(g => g.Key).Select(g =>
        {
            var ts = g.Select(m => m.Ms).OrderBy(x => x).ToArray();
            return new EstatAcao(cenario.Acoes[g.Key].Nome, ts.Length, ts.Average(), Percentil(ts, 95), g.Count(m => !m.Ok) / (double)ts.Length);
        }).ToList();

        return new ResultadoNivel(usuarios, tempos.Length, tempos.Length / segundos,
            tempos.Length == 0 ? 0 : tempos.Average(), Percentil(tempos, 50), Percentil(tempos, 95), Percentil(tempos, 99),
            tempos.Length == 0 ? 0 : tempos[^1], todas.Count == 0 ? 0 : todas.Count(m => !m.Ok) / (double)todas.Count, porAcao);
    }

    /// <summary>Uma linha por segundo no terminal, com vazao, p95 e erros daquele segundo.</summary>
    private async Task PainelAoVivoAsync(CancellationToken cancelar)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var segundo = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(cancelar))
            {
                segundo++;
                var lote = new List<double>();
                var errosLote = 0;
                while (_recentes.TryDequeue(out var m)) { lote.Add(m.Ms); if (!m.Ok) { errosLote++; } }
                lote.Sort();
                var p95 = Percentil([.. lote], 95);
                linhaDoTempo!.Add(new AmostraSegundo(relogioGeral.Elapsed.TotalSeconds, usuarios, lote.Count, p95, errosLote));
                var barra = new string('#', Math.Min(40, lote.Count / 100));
                Console.ForegroundColor = errosLote > 0 ? ConsoleColor.Red : ConsoleColor.Green;
                Console.WriteLine($"  [{segundo,3}s] {usuarios,5} usuarios | {lote.Count,6:N0} req/s | p95 {p95,8:N1} ms | erros {errosLote,4} | {barra}");
                Console.ResetColor();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public static double Percentil(double[] ordenados, int p)
    {
        if (ordenados.Length == 0) { return 0; }
        var i = (int)Math.Ceiling(p / 100.0 * ordenados.Length) - 1;
        return ordenados[Math.Clamp(i, 0, ordenados.Length - 1)];
    }
}

/// <summary>Onde o desempenho degrada e por que.</summary>
record Analise(int? NivelDegradacao, List<string> Conclusoes)
{
    public static Analise De(List<ResultadoNivel> r)
    {
        var conclusoes = new List<string>();
        if (r.Count == 0) { return new Analise(null, conclusoes); }

        var base0 = r[0];
        var maiorVazao = r.MaxBy(x => x.Vazao)!;
        conclusoes.Add($"Vazao maxima: {maiorVazao.Vazao:N0} requisicoes/s com {maiorVazao.Usuarios} usuarios simultaneos.");

        // Degradou: p95 tres vezes o do primeiro nivel (e acima de 500 ms), erro acima de 1% ou p95 acima de 5 s (RNF02).
        var degradou = r.FirstOrDefault(x => (x.P95 > 3 * base0.P95 && x.P95 > 500) || x.TaxaErro > 0.01 || x.P95 > 5000);
        if (degradou is null)
        {
            conclusoes.Add($"Sem degradacao ate {r[^1].Usuarios} usuarios: p95 de {r[^1].P95:N0} ms e {r[^1].TaxaErro:P1} de erros. O ponto de degradacao fica acima deste nivel.");
        }
        else
        {
            var motivo = degradou.TaxaErro > 0.01 ? $"erros em {degradou.TaxaErro:P1} das requisicoes"
                : degradou.P95 > 5000 ? $"p95 de {degradou.P95:N0} ms, acima do limite de 5 s do RNF02"
                : $"p95 subiu de {base0.P95:N0} ms para {degradou.P95:N0} ms";
            conclusoes.Add($"Ponto de degradacao: {degradou.Usuarios} usuarios simultaneos ({motivo}).");
        }

        // A vazao parou de crescer? (dobrou usuarios e ganhou menos de 10%)
        for (var i = 1; i < r.Count; i++)
        {
            if (r[i].Vazao < r[i - 1].Vazao * 1.10)
            {
                conclusoes.Add($"A vazao estabilizou a partir de {r[i - 1].Usuarios} usuarios (~{r[i - 1].Vazao:N0} req/s): mais usuarios so aumentam a fila e o tempo de resposta.");
                break;
            }
        }

        var maisLenta = r[^1].PorAcao.MaxBy(a => a.P95);
        if (maisLenta is not null)
        {
            var porque = maisLenta.Nome == "Login"
                ? "o login calcula o hash PBKDF2 da senha de proposito (lento para dificultar ataque de forca bruta) e e a operacao que mais usa CPU"
                : "e a consulta mais pesada no banco";
            conclusoes.Add($"Gargalo: \"{maisLenta.Nome}\" e a acao mais lenta no nivel maximo (p95 {maisLenta.P95:N0} ms), porque {porque}.");
        }

        var ok5s = r.Where(x => x.P95 <= 5000).Select(x => x.Usuarios).DefaultIfEmpty().Max();
        if (ok5s > 0) { conclusoes.Add($"RNF02 (resposta em ate 5 s): atendido ate {ok5s} usuarios simultaneos (p95 <= 5 s)."); }

        return new Analise(degradou?.Usuarios, conclusoes);
    }
}

static class Escrever
{
    public static void Titulo(string texto)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine();
        Console.WriteLine(new string('=', 92));
        Console.WriteLine($"  {texto}  ({DateTime.Now:dd/MM/yyyy HH:mm:ss})");
        Console.WriteLine(new string('=', 92));
        Console.ResetColor();
    }

    public static void Ok(string texto) { Console.ForegroundColor = ConsoleColor.Green; Console.WriteLine("  " + texto); Console.ResetColor(); }

    public static void Erro(string texto) { Console.ForegroundColor = ConsoleColor.Red; Console.WriteLine("  " + texto); Console.ResetColor(); }
}

/// <summary>Relatorio HTML com graficos em SVG (sem bibliotecas), mais JSON e CSV dos dados.</summary>
static class Relatorio
{
    public static string Gerar(Opcoes opcoes, List<ResultadoNivel> r, List<AmostraSegundo> tempo, Analise analise)
    {
        Directory.CreateDirectory(opcoes.Saida);
        File.WriteAllText(Path.Combine(opcoes.Saida, "resultados.json"), JsonSerializer.Serialize(new { opcoes, resultados = r, linhaDoTempo = tempo, analise }, new JsonSerializerOptions { WriteIndented = true }));
        var csv = new StringBuilder("usuarios;requisicoes;vazao_req_s;medio_ms;p50_ms;p95_ms;p99_ms;max_ms;taxa_erro\n");
        foreach (var x in r) { csv.AppendLine($"{x.Usuarios};{x.Total};{x.Vazao:F1};{x.Medio:F1};{x.P50:F1};{x.P95:F1};{x.P99:F1};{x.Max:F1};{x.TaxaErro:F4}"); }
        File.WriteAllText(Path.Combine(opcoes.Saida, "resultados.csv"), csv.ToString());

        var x0 = r.Select(v => v.Usuarios.ToString()).ToArray();
        var graficos = new StringBuilder();
        graficos.Append(Cartao("Vazao (requisicoes por segundo) x usuarios simultaneos", Linhas(x0, [("Vazao (req/s)", "var(--s1)", r.Select(v => v.Vazao).ToArray())], "req/s")));
        graficos.Append(Cartao("Tempo de resposta x usuarios simultaneos", Linhas(x0, [("Medio", "var(--s1)", r.Select(v => v.Medio).ToArray()), ("p95", "var(--s2)", r.Select(v => v.P95).ToArray()), ("p99", "var(--s3)", r.Select(v => v.P99).ToArray())], "ms")));
        graficos.Append(Cartao("Taxa de erro x usuarios simultaneos", Barras(x0, r.Select(v => v.TaxaErro * 100).ToArray(), "%")));
        if (tempo.Count > 1)
        {
            graficos.Append(Cartao("Linha do tempo do teste (cada ponto = 1 segundo)", Tempo(tempo)));
        }

        var tabela = new StringBuilder("<table><tr><th>Usuarios</th><th>Requisicoes</th><th>Vazao (req/s)</th><th>Medio (ms)</th><th>p50 (ms)</th><th>p95 (ms)</th><th>p99 (ms)</th><th>Max (ms)</th><th>Erros</th></tr>");
        foreach (var x in r)
        {
            var classe = x.Usuarios == analise.NivelDegradacao ? " class='degradou'" : "";
            tabela.Append($"<tr{classe}><td>{x.Usuarios}</td><td>{x.Total:N0}</td><td>{x.Vazao:N0}</td><td>{x.Medio:N1}</td><td>{x.P50:N1}</td><td>{x.P95:N1}</td><td>{x.P99:N1}</td><td>{x.Max:N0}</td><td>{x.TaxaErro:P2}</td></tr>");
        }
        tabela.Append("</table>");

        var porAcao = new StringBuilder("<table><tr><th>Acao</th>");
        foreach (var x in r) { porAcao.Append($"<th>p95 com {x.Usuarios}</th>"); }
        porAcao.Append("<th>Requisicoes (total)</th></tr>");
        foreach (var nome in r[0].PorAcao.Select(a => a.Nome))
        {
            porAcao.Append($"<tr><td>{nome}</td>");
            foreach (var x in r) { var a = x.PorAcao.FirstOrDefault(p => p.Nome == nome); porAcao.Append($"<td>{(a is null ? "-" : $"{a.P95:N1} ms")}</td>"); }
            porAcao.Append($"<td>{r.Sum(x => x.PorAcao.FirstOrDefault(p => p.Nome == nome)?.Total ?? 0):N0}</td></tr>");
        }
        porAcao.Append("</table>");

        var maior = r.MaxBy(v => v.Vazao)!;
        var html = $$"""
<!doctype html>
<html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Teste de carga ItaJobs</title>
<style>
:root { --fundo:#f6f7f9; --cartao:#fff; --texto:#1c2430; --suave:#5b6675; --borda:#e3e6eb; --grade:#e9ecf0; --s1:#2f6fdf; --s2:#e07b16; --s3:#c23b6b; --ok:#1f9d55; --falha:#d64545; }
@media (prefers-color-scheme: dark) { :root { --fundo:#12161c; --cartao:#1b2129; --texto:#e7ebf0; --suave:#9aa6b4; --borda:#2c3440; --grade:#262e38; } }
* { box-sizing:border-box } body { margin:0; font:15px/1.5 system-ui,Segoe UI,Roboto,sans-serif; background:var(--fundo); color:var(--texto) }
main { max-width:1100px; margin:0 auto; padding:24px 16px 64px } h1 { margin:0 0 4px; font-size:26px } .sub { color:var(--suave); margin:0 0 20px }
.numeros { display:grid; grid-template-columns:repeat(auto-fit,minmax(170px,1fr)); gap:12px; margin-bottom:20px }
.num { background:var(--cartao); border:1px solid var(--borda); border-radius:12px; padding:12px 14px } .num b { display:block; font-size:24px } .num span { color:var(--suave); font-size:13px }
.cartao { background:var(--cartao); border:1px solid var(--borda); border-radius:14px; padding:16px 20px; margin-bottom:16px } .cartao h2 { font-size:16px; margin:0 0 8px }
svg { width:100%; height:auto } svg text { fill:var(--suave); font-size:12px } .eixo { stroke:var(--grade) } .rotulo { fill:var(--texto); font-weight:600 }
.legenda span { display:inline-flex; align-items:center; gap:6px; margin-right:16px; font-size:13px; color:var(--suave) } .legenda i { width:12px; height:12px; border-radius:3px; display:inline-block }
table { width:100%; border-collapse:collapse; font-size:14px } th, td { text-align:right; padding:6px 8px; border-bottom:1px solid var(--borda) } th:first-child, td:first-child { text-align:left }
th { color:var(--suave); font-weight:600 } tr.degradou td { background:color-mix(in srgb, var(--s2) 14%, transparent); font-weight:600 }
ul { margin:0; padding-left:20px } li { margin:4px 0 }
.amb { color:var(--suave); font-size:13px }
</style></head><body><main>
<h1>Teste de carga e desempenho da API ItaJobs</h1>
<p class="sub">Executado em {{DateTime.Now:dd/MM/yyyy HH:mm:ss}} &middot; alvo {{opcoes.Alvo}} &middot; {{opcoes.Segundos}} s por nivel &middot; niveis: {{string.Join(", ", opcoes.Niveis)}} usuarios simultaneos</p>
<div class="numeros">
<div class="num"><b>{{maior.Vazao:N0}}</b><span>vazao maxima (req/s), com {{maior.Usuarios}} usuarios</span></div>
<div class="num"><b>{{r[0].P95:N0}} ms</b><span>p95 com {{r[0].Usuarios}} usuarios (uso normal)</span></div>
<div class="num"><b>{{r[^1].P95:N0}} ms</b><span>p95 com {{r[^1].Usuarios}} usuarios (maior carga)</span></div>
<div class="num"><b>{{r.Sum(v => v.Total):N0}}</b><span>requisicoes no teste</span></div>
<div class="num"><b>{{(r.Sum(v => v.TaxaErro * v.Total) / Math.Max(1, r.Sum(v => v.Total))):P2}}</b><span>taxa de erro geral</span></div>
</div>
<div class="cartao"><h2>Analise</h2><ul>{{string.Concat(analise.Conclusoes.Select(c => $"<li>{c}</li>"))}}</ul></div>
{{graficos}}
<div class="cartao"><h2>Resultados por nivel</h2>{{tabela}}<p class="amb">p95: 95% das requisicoes responderam em ate esse tempo. Linha destacada: ponto de degradacao.</p></div>
<div class="cartao"><h2>Tempo p95 por acao do usuario</h2>{{porAcao}}</div>
<div class="cartao"><h2>Como o teste funciona</h2><ul>
<li>Cada usuario virtual repete, sem pausa, acoes sorteadas com o peso do uso tipico: {{string.Join(", ", r[0].PorAcao.Select(a => a.Nome))}}.</li>
<li>Os niveis rodam em sequencia; os usuarios de cada nivel entram ao longo do primeiro segundo.</li>
<li>Erro = resposta diferente de 2xx ou sem resposta em 30 s.</li>
<li>Ambiente: {{Environment.OSVersion}}, {{Environment.ProcessorCount}} nucleos logicos, .NET {{Environment.Version}}. API e gerador de carga na mesma maquina (o gerador tambem consome CPU).</li>
<li>Dados brutos: resultados.json e resultados.csv nesta pasta.</li>
</ul></div>
</main></body></html>
""";
        var caminho = Path.GetFullPath(Path.Combine(opcoes.Saida, "index.html"));
        File.WriteAllText(caminho, html);
        return caminho;
    }

    static string Cartao(string titulo, string corpo) => $"<div class='cartao'><h2>{titulo}</h2>{corpo}</div>";

    static string Fmt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Grafico de linhas: eixo X categorico (niveis), varias series.</summary>
    static string Linhas(string[] x, (string Nome, string Cor, double[] V)[] series, string unidade)
    {
        const int L = 900, A = 300, E = 60, D = 20, T = 20, B = 40;
        var max = Math.Max(1, series.SelectMany(s => s.V).Max()) * 1.15;
        double Px(int i) => E + (x.Length == 1 ? (L - E - D) / 2.0 : i * (L - E - D) / (double)(x.Length - 1));
        double Py(double v) => T + (A - T - B) * (1 - v / max);
        var sb = new StringBuilder($"<svg viewBox='0 0 {L} {A}' role='img'>");
        for (var g = 0; g <= 4; g++)
        {
            var v = max * g / 4;
            sb.Append($"<line class='eixo' x1='{E}' x2='{L - D}' y1='{Fmt(Py(v))}' y2='{Fmt(Py(v))}'/><text x='{E - 8}' y='{Fmt(Py(v) + 4)}' text-anchor='end'>{v:N0}</text>");
        }
        for (var i = 0; i < x.Length; i++) { sb.Append($"<text x='{Fmt(Px(i))}' y='{A - 14}' text-anchor='middle'>{x[i]} usuarios</text>"); }
        foreach (var s in series)
        {
            var pontos = string.Join(" ", s.V.Select((v, i) => $"{Fmt(Px(i))},{Fmt(Py(v))}"));
            sb.Append($"<polyline fill='none' stroke='{s.Cor}' stroke-width='3' points='{pontos}'/>");
            for (var i = 0; i < s.V.Length; i++)
            {
                sb.Append($"<circle cx='{Fmt(Px(i))}' cy='{Fmt(Py(s.V[i]))}' r='5' fill='{s.Cor}'><title>{s.Nome}: {s.V[i]:N1} {unidade}</title></circle>");
                sb.Append($"<text class='rotulo' x='{Fmt(Px(i))}' y='{Fmt(Py(s.V[i]) - 10)}' text-anchor='middle'>{s.V[i]:N0}</text>");
            }
        }
        sb.Append("</svg><div class='legenda'>");
        foreach (var s in series) { sb.Append($"<span><i style='background:{s.Cor}'></i>{s.Nome} ({unidade})</span>"); }
        return sb.Append("</div>").ToString();
    }

    static string Barras(string[] x, double[] v, string unidade)
    {
        const int L = 900, A = 240, E = 60, D = 20, T = 20, B = 40;
        var max = Math.Max(1, v.Max()) * 1.2;
        var largura = (L - E - D) / (double)x.Length;
        var sb = new StringBuilder($"<svg viewBox='0 0 {L} {A}' role='img'>");
        for (var g = 0; g <= 4; g++)
        {
            var y = T + (A - T - B) * (1 - g / 4.0);
            sb.Append($"<line class='eixo' x1='{E}' x2='{L - D}' y1='{Fmt(y)}' y2='{Fmt(y)}'/><text x='{E - 8}' y='{Fmt(y + 4)}' text-anchor='end'>{max * g / 4:N1}</text>");
        }
        for (var i = 0; i < x.Length; i++)
        {
            var h = (A - T - B) * v[i] / max;
            var cx = E + largura * i + largura / 2;
            var cor = v[i] > 1 ? "var(--falha)" : "var(--ok)";
            sb.Append($"<rect x='{Fmt(cx - largura * 0.3)}' y='{Fmt(A - B - h)}' width='{Fmt(largura * 0.6)}' height='{Fmt(Math.Max(h, 1.5))}' rx='4' fill='{cor}'><title>{v[i]:N2} {unidade}</title></rect>");
            sb.Append($"<text class='rotulo' x='{Fmt(cx)}' y='{Fmt(A - B - h - 6)}' text-anchor='middle'>{v[i]:N2}%</text><text x='{Fmt(cx)}' y='{A - 14}' text-anchor='middle'>{x[i]} usuarios</text>");
        }
        return sb.Append("</svg>").ToString();
    }

    static string Tempo(List<AmostraSegundo> t)
    {
        const int L = 900, A = 280, E = 60, D = 60, T = 20, B = 40;
        var maxX = t.Max(p => p.Segundo);
        var minX = t.Min(p => p.Segundo);
        var maxV = Math.Max(1, t.Max(p => p.Vazao)) * 1.15;
        var maxP = Math.Max(1, t.Max(p => p.P95)) * 1.15;
        double Px(double s) => E + (s - minX) / Math.Max(1, maxX - minX) * (L - E - D);
        double PyV(double v) => T + (A - T - B) * (1 - v / maxV);
        double PyP(double v) => T + (A - T - B) * (1 - v / maxP);
        var sb = new StringBuilder($"<svg viewBox='0 0 {L} {A}' role='img'>");
        for (var g = 0; g <= 4; g++)
        {
            var y = T + (A - T - B) * (1 - g / 4.0);
            sb.Append($"<line class='eixo' x1='{E}' x2='{L - D}' y1='{Fmt(y)}' y2='{Fmt(y)}'/><text x='{E - 8}' y='{Fmt(y + 4)}' text-anchor='end'>{maxV * g / 4:N0}</text><text x='{L - D + 8}' y='{Fmt(y + 4)}'>{maxP * g / 4:N0}</text>");
        }
        foreach (var nivel in t.GroupBy(p => p.Usuarios))
        {
            var meio = Px(nivel.Average(p => p.Segundo));
            sb.Append($"<text x='{Fmt(meio)}' y='{A - 14}' text-anchor='middle'>{nivel.Key} usuarios</text>");
        }
        sb.Append($"<polyline fill='none' stroke='var(--s1)' stroke-width='2' points='{string.Join(" ", t.Select(p => $"{Fmt(Px(p.Segundo))},{Fmt(PyV(p.Vazao))}"))}'/>");
        sb.Append($"<polyline fill='none' stroke='var(--s2)' stroke-width='2' points='{string.Join(" ", t.Select(p => $"{Fmt(Px(p.Segundo))},{Fmt(PyP(p.P95))}"))}'/>");
        foreach (var p in t.Where(p => p.Erros > 0)) { sb.Append($"<circle cx='{Fmt(Px(p.Segundo))}' cy='{Fmt(PyV(p.Vazao))}' r='4' fill='var(--falha)'><title>{p.Erros} erros</title></circle>"); }
        return sb.Append("</svg><div class='legenda'><span><i style='background:var(--s1)'></i>Vazao (req/s, eixo esquerdo)</span><span><i style='background:var(--s2)'></i>p95 (ms, eixo direito)</span><span><i style='background:var(--falha)'></i>segundo com erro</span></div>").ToString();
    }
}
