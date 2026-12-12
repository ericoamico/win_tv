using System.Net;
using System.Net.Http;
using System.Xml;

namespace WinTv.Services;

/// <summary>Erro com mensagem já pronta para ser exibida ao usuário.</summary>
public class UserFacingException : Exception
{
    public UserFacingException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>O servidor foi encontrado, mas recusou a conta (senha errada, assinatura vencida...).</summary>
public sealed class AccountException : UserFacingException
{
    public AccountException(string message) : base(message) { }
}

public static class ErrorMessages
{
    public static string From(Exception ex, string context)
    {
        if (ex is AggregateException agg && agg.InnerExceptions.Count > 0)
            ex = agg.InnerExceptions[0];

        return ex switch
        {
            UserFacingException u => u.Message,
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } =>
                $"{context}: acesso negado pelo servidor. Verifique o usuário, a senha e se a assinatura está ativa.",
            HttpRequestException { StatusCode: HttpStatusCode.NotFound } =>
                $"{context}: o endereço não foi encontrado no servidor. Confira o link informado.",
            HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } =>
                $"{context}: o endereço do servidor não foi encontrado. Confira se ele foi digitado corretamente.",
            HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } =>
                $"{context}: não foi possível fazer uma conexão segura. Tente usar http:// no lugar de https://.",
            HttpRequestException { StatusCode: null, HttpRequestError: HttpRequestError.ConnectionError } =>
                $"{context}: o servidor não respondeu. Confira o endereço e a porta (por exemplo, http://servidor.com:8080).",
            HttpRequestException { StatusCode: not null } h =>
                $"{context}: o servidor respondeu com erro ({(int)h.StatusCode!}). Tente novamente mais tarde.",
            HttpRequestException =>
                $"{context}: não foi possível conectar ao servidor. Verifique o endereço e a sua conexão com a internet.",
            TaskCanceledException or TimeoutException =>
                $"{context}: o servidor demorou muito para responder. Tente novamente mais tarde.",
            FileNotFoundException or DirectoryNotFoundException =>
                $"{context}: o arquivo não foi encontrado.",
            UnauthorizedAccessException =>
                $"{context}: sem permissão para abrir o arquivo.",
            IOException =>
                $"{context}: não foi possível ler os dados.",
            UriFormatException =>
                $"{context}: o endereço informado não é válido.",
            XmlException or System.Text.Json.JsonException or FormatException or InvalidDataException =>
                $"{context}: o conteúdo recebido não está em um formato reconhecido.",
            _ => $"{context}: ocorreu um erro inesperado.",
        };
    }
}
