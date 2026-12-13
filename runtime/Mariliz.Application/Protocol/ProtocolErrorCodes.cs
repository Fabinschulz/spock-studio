namespace Mariliz.Application.Protocol;

public static class ProtocolErrorCodes
{
    public const string InvalidMessage = "INVALID_MESSAGE";
    public const string UnsupportedProtocol = "UNSUPPORTED_PROTOCOL";
    public const string MethodNotFound = "METHOD_NOT_FOUND";
    public const string InvalidParams = "INVALID_PARAMS";
    public const string MessageTooLarge = "MESSAGE_TOO_LARGE";
    public const string PathNotFound = "PATH_NOT_FOUND";
    public const string PathNotAllowed = "PATH_NOT_ALLOWED";
    public const string PathNotReadable = "PATH_NOT_READABLE";
    public const string Cancelled = "CANCELLED";
    public const string InternalError = "INTERNAL_ERROR";
    // A ação é só da pessoa pela interface, ou o ator do pedido não é o do canal que o fez (nunca o motor obedece ao ator declarado no pedido).
    public const string ActorNotPermitted = "ACTOR_NOT_PERMITTED";
}
