using System.ComponentModel.DataAnnotations;
using Itajobs_API.src.Services;

namespace Itajobs_API.Tests.Apoio
{
    /// <summary>
    /// Roda uma regra de negocio e devolve o codigo HTTP que a API responderia.
    /// Assim cada teste compara um numero: "esperado: 409" contra o obtido.
    /// </summary>
    public static class Api
    {
        /// <summary>Operacao que devolve algo: null ou false viram 404, como nos controllers.</summary>
        public static async Task<int> Status<T>(Func<Task<T>> acao, int sucesso = 200)
        {
            try
            {
                var resultado = await acao();
                return resultado is null || resultado is false ? 404 : sucesso;
            }
            catch (RegraNegocioException erro)
            {
                return Codigo(erro.Tipo);
            }
        }

        /// <summary>Operacao sem retorno (troca de senha, vinculo...): sucesso e 204.</summary>
        public static async Task<int> Status(Func<Task> acao, int sucesso = 204)
        {
            try
            {
                await acao();
                return sucesso;
            }
            catch (RegraNegocioException erro)
            {
                return Codigo(erro.Tipo);
            }
        }

        /// <summary>Validacao do corpo da requisicao ([Range], [Required]...): 400 se invalido.</summary>
        public static bool CorpoValido(object dto) =>
            Validator.TryValidateObject(dto, new ValidationContext(dto), [], validateAllProperties: true);

        /// <summary>O mesmo mapeamento do RegraNegocioFilter.</summary>
        public static int Codigo(TipoErro tipo) => tipo switch
        {
            TipoErro.NaoEncontrado => 404,
            TipoErro.Conflito => 409,
            TipoErro.NaoAutenticado => 401,
            TipoErro.Proibido => 403,
            TipoErro.Indisponivel => 503,
            _ => 400
        };
    }
}
