using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using KillPilot.Core.Protecao;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Core.Quarentena;

/// <summary>
/// Tudo o que ALTERA disco ou registro passa por aqui. Só LEITURAS (existe? qual o valor?) ficam fora.
/// Existe para que os testes com caminhos reais do sistema injetem um executor falso que falha se for
/// chamado: a proteção tem de bloquear ANTES de qualquer chamada, sem depender do modo simulação.
/// </summary>
public interface IExecutorDestrutivo
{
    void CriarPasta(string caminho);

    /// <summary>
    /// Cria a pasta da quarentena. Com <paramref name="protegida"/>, ela já nasce com ACL só para Administradores e
    /// SYSTEM (sem janela em que fique aberta) e oculta + sistema.
    /// </summary>
    void CriarPastaDaQuarentena(string caminho, bool protegida);

    /// <summary>
    /// Cria (ou, se já existe, reaplica o ACL em) a pasta de dados do app: só Administradores e SYSTEM têm acesso.
    /// Sem ocultar, para os logs continuarem fáceis de achar.
    /// </summary>
    void ProtegerPastaDeDados(string caminho);

    void MoverPasta(string origem, string destino);

    void ApagarPastaRecursiva(string caminho);

    /// <summary>Remove a pasta SOMENTE se estiver vazia.</summary>
    void ApagarPastaSeVazia(string? caminho);

    void ApagarArquivo(string caminho);

    /// <summary>reg export. Devolve o código de saída e o texto do reg.exe.</summary>
    (int Codigo, string Saida) ExportarChave(string nomeDaChave, string arquivoReg, VisaoRegistro visao);

    /// <summary>reg import. Devolve o código de saída e o texto do reg.exe.</summary>
    (int Codigo, string Saida) ImportarChave(string arquivoReg, VisaoRegistro visao);

    void ApagarArvoreDeChave(RaizRegistro raiz, VisaoRegistro visao, string caminho);

    void ApagarValor(RaizRegistro raiz, VisaoRegistro visao, string caminho, string nome);

    /// <summary>Cria a chave se preciso e grava SÓ este valor.</summary>
    void DefinirValor(RaizRegistro raiz, VisaoRegistro visao, string caminho, string nome, object dado, RegistryValueKind tipo);
}

public sealed partial class OperacoesDestrutivas
{
    /// <summary>O executor real. Privado: só <see cref="OperacoesDestrutivas"/> o cria.</summary>
    private sealed class ExecutorReal : IExecutorDestrutivo
    {
        public void CriarPasta(string caminho) => Directory.CreateDirectory(caminho);

        public void CriarPastaDaQuarentena(string caminho, bool protegida)
        {
            if (!protegida)
            {
                Directory.CreateDirectory(caminho);
                return;
            }

            var info = new DirectoryInfo(caminho);
            FileSystemAclExtensions.Create(info, SoAdministradores()); // criada JÁ com o ACL
            info.Attributes |= FileAttributes.Hidden | FileAttributes.System;
        }

        public void ProtegerPastaDeDados(string caminho)
        {
            var info = new DirectoryInfo(caminho);
            if (!info.Exists)
            {
                FileSystemAclExtensions.Create(info, SoAdministradores());
                return;
            }

            info.SetAccessControl(SoAdministradores());
        }

        private static DirectorySecurity SoAdministradores()
        {
            var seguranca = new DirectorySecurity();
            seguranca.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var heranca = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            {
                seguranca.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(sid, null), FileSystemRights.FullControl, heranca, PropagationFlags.None, AccessControlType.Allow));
            }

            return seguranca;
        }

        public void MoverPasta(string origem, string destino) => Directory.Move(origem, destino);

        public void ApagarPastaRecursiva(string caminho) => Directory.Delete(caminho, recursive: true);

        public void ApagarPastaSeVazia(string? caminho)
        {
            if (caminho is not null && Directory.Exists(caminho) && !Directory.EnumerateFileSystemEntries(caminho).Any())
            {
                Directory.Delete(caminho, recursive: false);
            }
        }

        public void ApagarArquivo(string caminho) => File.Delete(caminho);

        public (int Codigo, string Saida) ExportarChave(string nomeDaChave, string arquivoReg, VisaoRegistro visao)
        {
            var r = ExecutarRegExe("export", nomeDaChave, arquivoReg, "/y", VisaoParaRegExe(visao));
            return !File.Exists(arquivoReg) || new FileInfo(arquivoReg).Length == 0 ? (r.Codigo == 0 ? 1 : r.Codigo, r.Saida) : r;
        }

        public (int Codigo, string Saida) ImportarChave(string arquivoReg, VisaoRegistro visao) =>
            ExecutarRegExe("import", arquivoReg, VisaoParaRegExe(visao));

        public void ApagarArvoreDeChave(RaizRegistro raiz, VisaoRegistro visao, string caminho)
        {
            using var baseKey = AbrirBase(raiz, visao);
            baseKey.DeleteSubKeyTree(caminho, throwOnMissingSubKey: false);
        }

        public void ApagarValor(RaizRegistro raiz, VisaoRegistro visao, string caminho, string nome)
        {
            using var baseKey = AbrirBase(raiz, visao);
            using var chave = baseKey.OpenSubKey(caminho, writable: true);
            chave?.DeleteValue(nome, throwOnMissingValue: false);
        }

        public void DefinirValor(RaizRegistro raiz, VisaoRegistro visao, string caminho, string nome, object dado, RegistryValueKind tipo)
        {
            using var baseKey = AbrirBase(raiz, visao);
            using var chave = baseKey.CreateSubKey(caminho, writable: true);
            chave.SetValue(nome, dado, tipo);
        }

        private static (int Codigo, string Saida) ExecutarRegExe(params string[] argumentos)
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in argumentos)
            {
                info.ArgumentList.Add(a);
            }

            using var processo = Process.Start(info) ?? throw new InvalidOperationException("Não foi possível iniciar o reg.exe.");
            var saida = processo.StandardOutput.ReadToEndAsync();
            var erro = processo.StandardError.ReadToEndAsync();
            if (!processo.WaitForExit(TempoLimiteRegExe))
            {
                processo.Kill();
                throw new InvalidOperationException("O reg.exe demorou demais.");
            }

            return (processo.ExitCode, saida.Result + erro.Result);
        }
    }
}
