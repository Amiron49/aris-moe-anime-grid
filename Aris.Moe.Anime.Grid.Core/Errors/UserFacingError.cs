using FluentResults;

namespace Aris.Moe.Anime.Grid.Core.Errors;

public class UserFacingError : Error
{
    public UserFacingError(string message) : base(message)
    {
    }
}
