using CSharpFunctionalExtensions;
using FakeSurveyGenerator.Application.Abstractions;
using FakeSurveyGenerator.Application.Domain.Surveys;
using FakeSurveyGenerator.Application.DomainEvents;
using FakeSurveyGenerator.Application.Features.Surveys;
using FakeSurveyGenerator.Application.Features.Users;
using FakeSurveyGenerator.Application.Infrastructure.Caching;
using FakeSurveyGenerator.Application.Infrastructure.Identity;
using FakeSurveyGenerator.Application.Infrastructure.Notifications;
using FakeSurveyGenerator.Application.Infrastructure.Persistence;
using FakeSurveyGenerator.Application.Infrastructure.SurveyAnalysis;
using FakeSurveyGenerator.Application.Shared.Identity;
using FakeSurveyGenerator.Application.Shared.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Reflection;
using FakeSurveyGenerator.Application.Shared.Errors;
using FluentValidation;

namespace FakeSurveyGenerator.Application;

public static class HostApplicationBuilderConfiguration
{
    extension(IServiceCollection services)
    {
        private IServiceCollection AddCommandHandler<TCommand, TResult, THandler>()
            where TCommand : ICommand<TResult>
            where THandler : class, ICommandHandler<TCommand, TResult>
        {
            services.AddScoped<ICommandHandler<TCommand, TResult>, THandler>();
            return services;
        }

        private IServiceCollection AddQueryHandler<TQuery, TResult, THandler>()
            where TQuery : IQuery<TResult>
            where THandler : class, IQueryHandler<TQuery, TResult>
        {
            services.AddScoped<IQueryHandler<TQuery, TResult>, THandler>();
            return services;
        }

        private IServiceCollection AddDomainEventHandler<TEvent, THandler>()
            where TEvent : IDomainEvent
            where THandler : class, IDomainEventHandler<TEvent>
        {
            services.AddScoped<IDomainEventHandler<TEvent>, THandler>();
            services.AddScoped<IDomainEventHandler>(provider =>
                provider.GetRequiredService<IDomainEventHandler<TEvent>>());
            return services;
        }
    }

    extension(IHostApplicationBuilder builder)
    {
        private IHostApplicationBuilder AddBaseInfrastructure()
        {
            builder.Services.AddSingleton(TimeProvider.System);

            builder.Services.AddScoped<INotificationService, NotificationService>();

            builder.AddDatabaseConfiguration();
            builder.AddCacheConfiguration();
            builder.AddSurveyAnalysisConfiguration();

            return builder;
        }

        public IHostApplicationBuilder AddInfrastructure()
        {
            builder.AddBaseInfrastructure();
            builder.Services.AddSingleton<IUserService, SystemUserInfoService>();

            return builder;
        }

        public IHostApplicationBuilder AddInfrastructureForApi()
        {
            builder.AddBaseInfrastructure();
            builder.AddOAuthConfiguration();

            return builder;
        }

        public IHostApplicationBuilder AddApplication()
        {
            builder.Services
                .AddCommandHandler<CreateSurveyCommand, Result<SurveyModel, Error>, CreateSurveyCommandHandler>()
                .AddCommandHandler<AnalyzeSurveyCommand, Result<SurveyAnalysisModel, Error>, AnalyzeSurveyCommandHandler>()
                .AddCommandHandler<DeleteSurveyCommand, Result<int, Error>, DeleteSurveyCommandHandler>()
                .AddCommandHandler<RegisterUserCommand, Result<RegisterUserResult, Error>, RegisterUserCommandHandler>();

            builder.Services.AddQueryHandler<GetUserSurveysQuery, Result<List<UserSurveyModel>, Error>, GetUserSurveysQueryHandler>()
                .AddQueryHandler<GetSurveyDetailQuery, Result<SurveyModel, Error>, GetSurveyDetailQueryHandler>()
                .AddQueryHandler<GetUserQuery, Result<UserModel, Error>, GetUserQueryHandler>()
                .AddQueryHandler<IsUserRegisteredQuery, Result<UserRegistrationStatusModel, Error>, IsUserRegisteredQueryHandler>();

            builder.Services
                .AddDomainEventHandler<SurveyCreatedDomainEvent, SendNotificationWhenSurveyCreatedDomainEventHandler>();

            builder.Services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());

            builder.Services.AddScoped<IEventBus, DomainEventPublisher>();

            return builder;
        }
    }
}