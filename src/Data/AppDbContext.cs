using Microsoft.EntityFrameworkCore;
using Itajobs_API.src.Models;

namespace Itajobs_API.src.Data
{
    /// <summary>
    /// Contexto do EF Core: a ponte entre as classes de <c>Models</c> e as tabelas do
    /// banco. Cada <c>DbSet</c> declarado aqui vira uma tabela.
    /// </summary>
    /// <remarks>
    /// Registrado no <c>Program.cs</c> com <c>AddDbContext</c>. Depois de mexer num
    /// Model ou adicionar um DbSet, gere a migration:
    /// <code>dotnet ef migrations add NomeDaMudanca</code>
    /// </remarks>
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Contato> Contatos { get; set; }

        public DbSet<Endereco> Enderecos { get; set; }

        public DbSet<UsuarioEmpresa> Empresas { get; set; }

        public DbSet<UsuarioCandidato> Candidatos { get; set; }

        public DbSet<Vaga> Vagas { get; set; }

        public DbSet<Curriculo> Curriculos { get; set; }

        public DbSet<LogExperiencia> Experiencias { get; set; }

        public DbSet<LogHabilidade> Habilidades { get; set; }

        public DbSet<Candidatura> Candidaturas { get; set; }

        public DbSet<LogFormacao> Formacoes { get; set; }

        public DbSet<LogCurso> Cursos { get; set; }

        public DbSet<LogProjeto> Projetos { get; set; }

        public DbSet<LogIdioma> Idiomas { get; set; }

        public DbSet<CurriculoArquivo> CurriculoArquivos { get; set; }

        public DbSet<EmpresaArquivo> EmpresaArquivos { get; set; }

        public DbSet<VagaPalavraChave> VagaPalavrasChave { get; set; }

        public DbSet<RecuperacaoSenha> RecuperacoesSenha { get; set; }

        public DbSet<IdentidadeExterna> IdentidadesExternas { get; set; }

        public DbSet<AvaliacaoEmpresa> Avaliacoes { get; set; }

        public DbSet<CurriculoAcesso> CurriculoAcessos { get; set; }

        public DbSet<MensagemContato> Mensagens { get; set; }

        public DbSet<EmpresaComprovante> Comprovantes { get; set; }

        /// <summary>Enums viram texto no banco ("Aberta", "EmAnalise"...), nao numero.</summary>
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<StatusVaga>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<TipoContrato>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<Jornada>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<StatusCandidatura>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<NivelFormacao>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<NivelIdioma>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<TipoArquivo>().HaveConversion<string>().HaveMaxLength(10);
            configurationBuilder.Properties<Modalidade>().HaveConversion<string>().HaveMaxLength(20);
            configurationBuilder.Properties<TipoImagemEmpresa>().HaveConversion<string>().HaveMaxLength(10);
            configurationBuilder.Properties<VisibilidadeCurriculo>().HaveConversion<string>().HaveMaxLength(10);
            configurationBuilder.Properties<TipoAcessoCurriculo>().HaveConversion<string>().HaveMaxLength(10);
            configurationBuilder.Properties<StatusMensagem>().HaveConversion<string>().HaveMaxLength(10);
            configurationBuilder.Properties<StatusComprovante>().HaveConversion<string>().HaveMaxLength(10);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Nomes de tabela e regras de FK iguais ao "tabelas itajobs ver2.sql" do
            // itajobs-banco. Os nomes das colunas estao nos [Column] dos Models.
            // E-mail guardado sempre minusculo e sem espacos, e unico entre TODOS os
            // contatos (candidatos e empresas). O indice unico e de expressao,
            // lower(btrim(email)), e fica no SQL da migration (o EF nao gera indice de
            // expressao). Este indice simples atende as buscas "email = @x" do login.
            modelBuilder.Entity<Contato>(entidade =>
            {
                entidade.ToTable("contato", t => t.HasCheckConstraint(
                    "ck_contato_email_normalizado", "email = lower(btrim(email)) AND email <> ''"));
                entidade.HasIndex(c => c.Email);
            });

            modelBuilder.Entity<Endereco>().ToTable("endereco");

            modelBuilder.Entity<UsuarioEmpresa>(entidade =>
            {
                entidade.ToTable("usuario_empresa");
                entidade.HasIndex(e => e.Cnpj).IsUnique();

                entidade.HasOne(e => e.Endereco).WithMany()
                    .HasForeignKey(e => e.IdEndereco).OnDelete(DeleteBehavior.Restrict);
                entidade.HasOne(e => e.Contato).WithMany()
                    .HasForeignKey(e => e.IdContato).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<UsuarioCandidato>(entidade =>
            {
                entidade.ToTable("usuario_candidato");
                entidade.HasIndex(c => c.Cpf).IsUnique();

                entidade.HasOne(c => c.Endereco).WithMany()
                    .HasForeignKey(c => c.IdEndereco).OnDelete(DeleteBehavior.Restrict);
                entidade.HasOne(c => c.Contato).WithMany()
                    .HasForeignKey(c => c.IdContato).OnDelete(DeleteBehavior.Restrict);
            });

            // 1:* empresa -> imagens (logo, banner, galeria)
            modelBuilder.Entity<EmpresaArquivo>(entidade =>
            {
                entidade.ToTable("empresa_arquivo", t =>
                {
                    t.HasCheckConstraint("ck_empresa_arquivo_tipo", "tipo IN ('Logo', 'Banner', 'Galeria')");
                    t.HasCheckConstraint("ck_empresa_arquivo_ordem", "ordem >= 0");
                    t.HasCheckConstraint("ck_empresa_arquivo_content_type",
                        "content_type IN ('image/jpeg', 'image/png', 'image/webp')");
                    t.HasCheckConstraint("ck_empresa_arquivo_tamanho", "tamanho > 0");
                });

                entidade.Property(a => a.Ordem).HasDefaultValue(0);
                entidade.Property(a => a.EnviadoEm)
                    .HasColumnType("timestamp with time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

                // Uma logo e um banner por empresa; a galeria aceita varias.
                entidade.HasIndex(a => new { a.IdEmpresa, a.Tipo })
                    .IsUnique()
                    .HasFilter("tipo IN ('Logo', 'Banner')")
                    .HasDatabaseName("ux_empresa_arquivo_logo_banner");
                entidade.HasIndex(a => new { a.IdEmpresa, a.Tipo, a.Ordem, a.Id })
                    .HasDatabaseName("ix_empresa_arquivo_galeria");

                entidade.HasOne<UsuarioEmpresa>().WithMany(e => e.Imagens)
                    .HasForeignKey(a => a.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
            });

            // 1:* empresa -> vaga
            modelBuilder.Entity<Vaga>(entidade =>
            {
                entidade.ToTable("vaga", t =>
                {
                    // A combinar (tudo nulo), fixo (so salario) ou faixa (minimo + maximo).
                    // Os IS NOT NULL sao obrigatorios: num CHECK, comparacao com NULL da
                    // "desconhecido" e o Postgres deixa passar. Sem eles, faixa so com o
                    // minimo (salario_maximo NULL) entraria.
                    t.HasCheckConstraint("ck_vaga_remuneracao",
                        "(salario IS NULL AND salario_minimo IS NULL AND salario_maximo IS NULL)"
                        + " OR (salario IS NOT NULL AND salario > 0"
                        + " AND salario_minimo IS NULL AND salario_maximo IS NULL)"
                        + " OR (salario IS NULL AND salario_minimo IS NOT NULL AND salario_maximo IS NOT NULL"
                        + " AND salario_minimo > 0 AND salario_maximo >= salario_minimo)");
                    t.HasCheckConstraint("ck_vaga_modalidade",
                        "modalidade IS NULL OR modalidade IN ('Presencial', 'Hibrido', 'Remoto')");
                    t.HasCheckConstraint("ck_vaga_tipo_contrato",
                        "tipo_contrato IN ('Clt', 'Pj', 'Estagio', 'Temporario', 'Aprendiz', 'Diaria')");
                });

                // A busca publica filtra por status e ordena pela data.
                entidade.HasIndex(v => new { v.Status, v.DataPublicacao });

                // Busca ativa (status + vencimento) e rotina de encerramento.
                entidade.HasIndex(v => new { v.Status, v.ExpiraEm });

                entidade.Property(v => v.DataPublicacao)
                    .HasColumnType("timestamp without time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");
                entidade.Property(v => v.ExpiraEm).HasColumnType("timestamp with time zone");

                entidade.HasOne(v => v.Empresa).WithMany(e => e.Vagas)
                    .HasForeignKey(v => v.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(v => v.PalavrasChave).WithOne()
                    .HasForeignKey(p => p.IdVaga).OnDelete(DeleteBehavior.Cascade);
            });

            // O indice unico (id_vaga, lower(btrim(descricao))) e de expressao: fica no
            // SQL da migration.
            modelBuilder.Entity<VagaPalavraChave>().ToTable("vaga_palavra_chave", t =>
                t.HasCheckConstraint("ck_vaga_palavra_chave_descricao",
                    "descricao = btrim(descricao) AND descricao <> ''"));

            // "Esqueci minha senha": de um candidato OU de uma empresa.
            modelBuilder.Entity<RecuperacaoSenha>(entidade =>
            {
                entidade.ToTable("recuperacao_senha", t =>
                {
                    t.HasCheckConstraint("ck_recuperacao_senha_titular", "(id_candidato IS NULL) <> (id_empresa IS NULL)");
                    t.HasCheckConstraint("ck_recuperacao_senha_expira", "expira_em > criado_em");
                });

                entidade.HasIndex(r => r.TokenHash).IsUnique();
                entidade.Property(r => r.CriadoEm)
                    .HasColumnType("timestamp with time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");
                entidade.Property(r => r.ExpiraEm).HasColumnType("timestamp with time zone");
                entidade.Property(r => r.UtilizadoEm).HasColumnType("timestamp with time zone");

                entidade.HasOne<UsuarioCandidato>().WithMany()
                    .HasForeignKey(r => r.IdCandidato).OnDelete(DeleteBehavior.Cascade);
                entidade.HasOne<UsuarioEmpresa>().WithMany()
                    .HasForeignKey(r => r.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
            });

            // Login com Google: o "sub" do Google ligado a um candidato OU a uma empresa.
            modelBuilder.Entity<IdentidadeExterna>(entidade =>
            {
                entidade.ToTable("identidade_externa", t =>
                {
                    t.HasCheckConstraint("ck_identidade_externa_titular", "(id_candidato IS NULL) <> (id_empresa IS NULL)");
                    t.HasCheckConstraint("ck_identidade_externa_provedor", "provedor IN ('google')");
                    t.HasCheckConstraint("ck_identidade_externa_identificador", "identificador_externo <> ''");
                });

                entidade.HasIndex(i => new { i.Provedor, i.IdentificadorExterno }).IsUnique();
                entidade.Property(i => i.CriadoEm)
                    .HasColumnType("timestamp with time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

                entidade.HasOne<UsuarioCandidato>().WithMany()
                    .HasForeignKey(i => i.IdCandidato).OnDelete(DeleteBehavior.Cascade);
                entidade.HasOne<UsuarioEmpresa>().WithMany()
                    .HasForeignKey(i => i.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
            });

            // 1:1 candidato -> curriculo, e 1:* curriculo -> itens e arquivos
            modelBuilder.Entity<Curriculo>(entidade =>
            {
                entidade.ToTable("curriculo", t => t.HasCheckConstraint(
                    "ck_curriculo_visibilidade", "visibilidade IN ('Publico', 'Restrito')"));
                entidade.HasIndex(c => c.IdCandidato).IsUnique();
                entidade.Property(c => c.Visibilidade).HasDefaultValue(VisibilidadeCurriculo.Publico);

                entidade.HasOne(c => c.Candidato).WithOne(c => c.Curriculo)
                    .HasForeignKey<Curriculo>(c => c.IdCandidato).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Experiencias).WithOne()
                    .HasForeignKey(e => e.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Habilidades).WithOne()
                    .HasForeignKey(h => h.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Formacoes).WithOne()
                    .HasForeignKey(f => f.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Cursos).WithOne()
                    .HasForeignKey(c => c.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Projetos).WithOne()
                    .HasForeignKey(p => p.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Idiomas).WithOne()
                    .HasForeignKey(i => i.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
                entidade.HasMany(c => c.Arquivos).WithOne()
                    .HasForeignKey(a => a.IdCurriculo).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LogExperiencia>().ToTable("logs_experiencias");

            // Habilidade e idioma nao se repetem no curriculo. O Service ja confere, mas
            // duas requests ao mesmo tempo passariam juntas pela checagem: o indice unico
            // (id_curriculo, lower(btrim(...))) fecha essa corrida. E de expressao, entao
            // fica no SQL da migration.
            modelBuilder.Entity<LogHabilidade>().ToTable("logs_habilidades");

            modelBuilder.Entity<LogFormacao>().ToTable("logs_formacoes");

            modelBuilder.Entity<LogCurso>().ToTable("logs_cursos");

            modelBuilder.Entity<LogProjeto>().ToTable("logs_projetos");

            modelBuilder.Entity<LogIdioma>().ToTable("logs_idiomas");

            modelBuilder.Entity<CurriculoArquivo>(entidade =>
            {
                entidade.ToTable("curriculo_arquivo");
                entidade.HasKey(a => new { a.IdCurriculo, a.Tipo });
                entidade.Property(a => a.EnviadoEm).HasColumnType("timestamp without time zone");
            });

            // *:* empresa <-> candidato (a nota que o candidato deu)
            modelBuilder.Entity<AvaliacaoEmpresa>(entidade =>
            {
                entidade.ToTable("avaliacao_empresa", t => t.HasCheckConstraint("ck_avaliacao_nota", "nota BETWEEN 1 AND 5"));
                entidade.HasKey(a => new { a.IdEmpresa, a.IdCandidato });

                entidade.Property(a => a.Data)
                    .HasColumnType("timestamp without time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");

                entidade.HasOne(a => a.Empresa).WithMany(e => e.Avaliacoes)
                    .HasForeignKey(a => a.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
                entidade.HasOne(a => a.Candidato).WithMany()
                    .HasForeignKey(a => a.IdCandidato).OnDelete(DeleteBehavior.Cascade);
            });

            // Leituras de curriculo por empresas (US13). Sobrevive a exclusao do curriculo
            // (SET NULL) e some com a conta do candidato ou da empresa (CASCADE).
            modelBuilder.Entity<CurriculoAcesso>(entidade =>
            {
                entidade.ToTable("curriculo_acesso", t => t.HasCheckConstraint(
                    "ck_curriculo_acesso_tipo", "tipo IN ('Consulta', 'Foto', 'Pdf')"));

                entidade.Property(a => a.AcessadoEm)
                    .HasColumnType("timestamp with time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");
                entidade.HasIndex(a => new { a.IdCandidato, a.AcessadoEm });

                entidade.HasOne<UsuarioCandidato>().WithMany()
                    .HasForeignKey(a => a.IdCandidato).OnDelete(DeleteBehavior.Cascade);
                entidade.HasOne<Curriculo>().WithMany()
                    .HasForeignKey(a => a.IdCurriculo).OnDelete(DeleteBehavior.SetNull);
                entidade.HasOne(a => a.Empresa).WithMany()
                    .HasForeignKey(a => a.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
            });

            // Mensagens empresa -> candidato (RF13). A chave de idempotencia e unica por
            // empresa: dois envios iguais ao mesmo tempo nao viram duas mensagens.
            modelBuilder.Entity<MensagemContato>(entidade =>
            {
                entidade.ToTable("mensagem_contato", t =>
                {
                    t.HasCheckConstraint("ck_mensagem_contato_status", "status IN ('Pendente', 'Enviada', 'Falhou')");
                    t.HasCheckConstraint("ck_mensagem_contato_assunto", "btrim(assunto) <> ''");
                    t.HasCheckConstraint("ck_mensagem_contato_corpo", "btrim(corpo) <> ''");
                    t.HasCheckConstraint("ck_mensagem_contato_tentativas", "tentativas >= 0");
                });

                entidade.Property(m => m.Tentativas).HasDefaultValue(0);
                entidade.Property(m => m.CriadaEm)
                    .HasColumnType("timestamp with time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");
                entidade.Property(m => m.EnviadaEm).HasColumnType("timestamp with time zone");

                entidade.HasIndex(m => new { m.IdEmpresa, m.ChaveIdempotencia })
                    .IsUnique()
                    .HasFilter("chave_idempotencia IS NOT NULL")
                    .HasDatabaseName("ux_mensagem_contato_idempotencia");
                entidade.HasIndex(m => new { m.IdEmpresa, m.CriadaEm });

                entidade.HasOne(m => m.Empresa).WithMany()
                    .HasForeignKey(m => m.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
                entidade.HasOne(m => m.Candidato).WithMany()
                    .HasForeignKey(m => m.IdCandidato).OnDelete(DeleteBehavior.Cascade);
            });

            // 1:1 empresa -> comprovante de localizacao (RN11)
            modelBuilder.Entity<EmpresaComprovante>(entidade =>
            {
                entidade.ToTable("empresa_comprovante", t =>
                {
                    t.HasCheckConstraint("ck_empresa_comprovante_content_type",
                        "content_type IN ('application/pdf', 'image/jpeg', 'image/png')");
                    t.HasCheckConstraint("ck_empresa_comprovante_tamanho", "tamanho > 0");
                    t.HasCheckConstraint("ck_empresa_comprovante_status",
                        "status IN ('EmAnalise', 'Aprovado', 'Recusado')");
                });

                entidade.HasKey(c => c.IdEmpresa);
                entidade.Property(c => c.Status).HasDefaultValue(StatusComprovante.EmAnalise);
                entidade.Property(c => c.EnviadoEm).HasColumnType("timestamp with time zone");
                entidade.Property(c => c.AnalisadoEm).HasColumnType("timestamp with time zone");

                entidade.HasOne<UsuarioEmpresa>().WithOne()
                    .HasForeignKey<EmpresaComprovante>(c => c.IdEmpresa).OnDelete(DeleteBehavior.Cascade);
            });

            // *:* vaga <-> candidato
            modelBuilder.Entity<Candidatura>(entidade =>
            {
                // RN07: a chave (vaga, candidato) vale para o historico todo; desistir grava
                // Retirada/Cancelada em vez de apagar a linha.
                entidade.ToTable("candidatura", t => t.HasCheckConstraint("ck_candidatura_status",
                    "status IN ('Recebida', 'EmAnalise', 'Aprovada', 'Recusada', 'Retirada', 'Cancelada')"));
                entidade.HasKey(c => new { c.IdVaga, c.IdCandidato });

                entidade.Property(c => c.DataCandidatura)
                    .HasColumnType("timestamp without time zone")
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");
                entidade.Property(c => c.DataStatus).HasColumnType("timestamp without time zone");

                entidade.HasOne(c => c.Vaga).WithMany(v => v.Candidaturas)
                    .HasForeignKey(c => c.IdVaga).OnDelete(DeleteBehavior.Cascade);
                entidade.HasOne(c => c.Candidato).WithMany(c => c.Candidaturas)
                    .HasForeignKey(c => c.IdCandidato).OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}
