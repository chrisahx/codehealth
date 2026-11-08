using CodeHealth.Cli.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace CodeHealth.Cli.Tests.Infrastructure;

public sealed class TypeRegistrarTests
{
    [Fact]
    public void Registered_types_instances_and_factories_are_resolved()
    {
        var registrar = new TypeRegistrar(new ServiceCollection());
        registrar.Register(typeof(IService), typeof(Service));
        var instance = new object();
        registrar.RegisterInstance(typeof(object), instance);
        var calls = 0;
        registrar.RegisterLazy(typeof(string), () => { calls++; return "lazy"; });
        var resolver = registrar.Build();
        using var lifetime = (IDisposable)resolver;
        resolver.Resolve(typeof(IService)).ShouldBeOfType<Service>();
        resolver.Resolve(typeof(object)).ShouldBeSameAs(instance);
        calls.ShouldBe(0);
        resolver.Resolve(typeof(string)).ShouldBe("lazy");
        resolver.Resolve(typeof(string)).ShouldBe("lazy");
        calls.ShouldBe(1);
        resolver.Resolve(null).ShouldBeNull();
    }

    [Fact]
    public void Resolver_disposes_services_it_owns()
    {
        var registrar = new TypeRegistrar(new ServiceCollection());
        registrar.Register(typeof(Service), typeof(Service));
        var resolver = registrar.Build();
        var service = (Service)resolver.Resolve(typeof(Service))!;
        ((IDisposable)resolver).Dispose();
        service.Disposed.ShouldBeTrue();
    }

    public interface IService;
    public sealed class Service : IService, IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
