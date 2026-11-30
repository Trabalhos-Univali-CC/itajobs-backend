namespace Itajobs_API.src.Models
{
    // Guardados no banco como texto (ver AppDbContext) e trafegados no JSON em
    // camelCase: "aberta", "emAnalise", "meioPeriodo"...

    /// <summary>Se a vaga ainda aceita candidaturas.</summary>
    public enum StatusVaga
    {
        Aberta,
        Encerrada
    }

    public enum TipoContrato
    {
        Clt,
        Pj,
        Estagio,
        Temporario,
        Aprendiz,
        /// <summary>Trabalho por dia (diarista, bico de descarga no porto...).</summary>
        Diaria
    }

    /// <summary>Onde o trabalho acontece. Opcional na vaga.</summary>
    public enum Modalidade
    {
        Presencial,
        Hibrido,
        Remoto
    }

    /// <summary>
    /// Imagens do perfil da empresa: uma logo, um banner e varias fotos de galeria.
    /// </summary>
    public enum TipoImagemEmpresa
    {
        Logo,
        Banner,
        Galeria
    }

    public enum Jornada
    {
        Integral,
        MeioPeriodo,
        Noturno,
        /// <summary>Plantao/escala (12x36, 6x1...), comum no porto e na pesca.</summary>
        Escala
    }

    /// <summary>
    /// Andamento da candidatura. Os quatro primeiros sao controlados pela empresa dona da
    /// vaga. Retirada e Cancelada encerram a participacao (RN07): a linha fica no
    /// historico e o candidato nao se candidata de novo a mesma vaga.
    /// </summary>
    public enum StatusCandidatura
    {
        Recebida,
        EmAnalise,
        Aprovada,
        Recusada,
        /// <summary>O candidato desistiu.</summary>
        Retirada,
        /// <summary>A empresa dona da vaga cancelou.</summary>
        Cancelada
    }

    public enum NivelFormacao
    {
        Fundamental,
        Medio,
        Tecnico,
        Superior,
        PosGraduacao
    }

    public enum NivelIdioma
    {
        Basico,
        Intermediario,
        Avancado,
        Fluente,
        Nativo
    }

    /// <summary>Os arquivos que um curriculo pode ter: um de cada.</summary>
    public enum TipoArquivo
    {
        Pdf,
        Foto
    }

    /// <summary>
    /// Quem le o curriculo (RN06/RN13). Publico: o titular e qualquer empresa logada.
    /// Restrito: so o titular; para as empresas e como se nao houvesse curriculo.
    /// </summary>
    public enum VisibilidadeCurriculo
    {
        Publico,
        Restrito
    }

    /// <summary>O que a empresa abriu do curriculo (registro de acesso, US13).</summary>
    public enum TipoAcessoCurriculo
    {
        Consulta,
        Foto,
        Pdf
    }

    /// <summary>Resultado do envio de uma mensagem da empresa ao candidato (US14).</summary>
    public enum StatusMensagem
    {
        /// <summary>Gravada, envio em andamento.</summary>
        Pendente,
        Enviada,
        /// <summary>O servidor de e-mail recusou ou nao respondeu. Pode reenviar.</summary>
        Falhou
    }

    /// <summary>Analise do comprovante de localizacao da empresa (RN11).</summary>
    public enum StatusComprovante
    {
        EmAnalise,
        Aprovado,
        Recusado
    }
}
