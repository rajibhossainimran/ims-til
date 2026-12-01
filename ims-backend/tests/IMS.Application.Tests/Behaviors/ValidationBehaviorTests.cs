using FluentValidation;
using IMS.Application.Common.Behaviors;
using IMS.Application.Common.Exceptions;
using MediatR;

namespace IMS.Application.Tests.Behaviors
{
    public class ValidationBehaviorTests
    {
        public record Ping(string Name) : IRequest<string>;

        private class PingValidator : AbstractValidator<Ping>
        {
            public PingValidator() => RuleFor(x => x.Name).NotEmpty();
        }

        private static Task<string> Run(string name) =>
            new ValidationBehavior<Ping, string>([new PingValidator()])
                .Handle(new Ping(name), _ => Task.FromResult("ok"), CancellationToken.None);

        [Fact]
        public async Task InvalidRequest_Throws() =>
            await Assert.ThrowsAsync<BadRequestException>(() => Run(""));

        [Fact]
        public async Task ValidRequest_CallsHandler() => Assert.Equal("ok", await Run("x"));
    }
}
