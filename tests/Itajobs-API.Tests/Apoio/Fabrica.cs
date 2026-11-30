using Itajobs_API.src.Models;
using Itajobs_API.src.Services;

namespace Itajobs_API.Tests.Apoio
{
    /// <summary>Monta entidades e usuarios de teste com valores validos.</summary>
    public static class Fabrica
    {
        private static int _sequencia = Random.Shared.Next(1_000, 9_000) * 1_000;

        public static int Proximo() => Interlocked.Increment(ref _sequencia);

        public static UsuarioLogado Candidato(int id) => new(Perfis.Candidato, id, "Candidato");

        public static UsuarioLogado Empresa(int id) => new(Perfis.Empresa, id, "Empresa");

        public static UsuarioEmpresa NovaEmpresa(int? id = null)
        {
            var n = Proximo();
            return new UsuarioEmpresa
            {
                Id = id ?? 0,
                Nome = $"Empresa Teste {n}",
                Cnpj = n.ToString("D14"),
                SenhaHash = "hash",
                Endereco = Endereco(),
                Contato = new Contato { Email = $"empresa.{n}@teste.itajobs.local", Telefone = "47999990000" }
            };
        }

        public static UsuarioCandidato NovoCandidato(int? id = null, bool comCurriculo = false)
        {
            var n = Proximo();
            var candidato = new UsuarioCandidato
            {
                Id = id ?? 0,
                Nome = "Candidato",
                Sobrenome = $"Teste {n}",
                Cpf = n.ToString("D11"),
                SenhaHash = "hash",
                Endereco = Endereco(),
                Contato = new Contato { Email = $"candidato.{n}@teste.itajobs.local", Telefone = "47999990000" }
            };

            if (comCurriculo)
            {
                candidato.Curriculo = new Curriculo { Id = id ?? 0, IdCandidato = id ?? 0, Candidato = candidato };
            }

            return candidato;
        }

        public static Vaga NovaVaga(UsuarioEmpresa empresa, DateTime expiraEm, StatusVaga status = StatusVaga.Aberta, int id = 0) => new()
        {
            Id = id,
            IdEmpresa = empresa.Id,
            Empresa = empresa,
            Cargo = "Soldador",
            Descricao = "Vaga de teste",
            TipoContrato = TipoContrato.Clt,
            Jornada = Jornada.Integral,
            Status = status,
            ExpiraEm = expiraEm
        };

        private static Endereco Endereco() => new()
        {
            Cep = "88301001",
            Cidade = "Itajai",
            Bairro = "Centro",
            Rua = "Rua Teste",
            Numero = "1"
        };

        /// <summary>Um CPF com digitos verificadores validos, diferente a cada chamada.</summary>
        public static string CpfValido()
        {
            var n = (Proximo() % 999_999_999).ToString("D9");
            int Digito(string parcial)
            {
                var soma = 0;
                for (var i = 0; i < parcial.Length; i++)
                {
                    soma += (parcial[i] - '0') * (parcial.Length + 1 - i);
                }

                var resto = soma * 10 % 11;
                return resto == 10 ? 0 : resto;
            }

            var d1 = Digito(n);
            var d2 = Digito(n + d1);
            return $"{n}{d1}{d2}";
        }

        /// <summary>Bytes minimos que passam como PNG pela assinatura.</summary>
        public static byte[] Png() =>
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
    }
}
