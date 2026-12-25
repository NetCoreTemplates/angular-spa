using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using MyApp.ServiceModel;
using NUnit.Framework;
using ServiceStack;

namespace MyApp.Tests;

public class BookingsTests
{
    TestApp app = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => app = new TestApp();

    [OneTimeTearDown]
    public void OneTimeTearDown() => app.Dispose();

    static CreateBooking NewBooking(string name) => new()
    {
        Name = name,
        RoomType = RoomType.Queen,
        RoomNumber = 5,
        Cost = 99,
        BookingStartDate = DateTime.UtcNow.AddDays(1),
    };

    [Test]
    public async Task Anonymous_users_cannot_query_bookings()
    {
        var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var response = await http.GetAsync("/api/QueryBookings");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Users_without_the_role_cannot_query_bookings()
    {
        var client = await app.CreateApiClientAsync("test@email.com");
        var api = await client.ApiAsync(new QueryBookings());
        Assert.That(api.Error?.ErrorCode, Is.EqualTo("Forbidden"));
    }

    [Test]
    public async Task Employee_can_create_update_and_query_bookings()
    {
        var client = await app.CreateApiClientAsync("employee@email.com");

        var id = (await client.PostAsync(NewBooking("Test"))).Id.ToInt();
        await client.PatchAsync(new UpdateBooking { Id = id, Cost = 101 });

        var booking = (await client.GetAsync(new QueryBookings { Id = id })).Results.Single();
        Assert.That(booking.Name, Is.EqualTo("Test"));
        Assert.That(booking.Cost, Is.EqualTo(101));
        Assert.That(booking.CreatedBy, Is.EqualTo("employee@email.com"));
    }

    [Test]
    public async Task Invalid_bookings_return_field_errors()
    {
        var client = await app.CreateApiClientAsync("employee@email.com");
        var api = await client.ApiAsync(new CreateBooking { Name = "", RoomNumber = 1, Cost = 1 });
        Assert.That(api.Error?.Errors.Select(x => x.FieldName), Is.EquivalentTo(new[] { nameof(CreateBooking.Name) }));
    }

    [Test]
    public async Task Only_managers_can_delete_bookings()
    {
        var employee = await app.CreateApiClientAsync("employee@email.com");
        var manager = await app.CreateApiClientAsync("manager@email.com");
        var id = (await employee.PostAsync(NewBooking("Delete me"))).Id.ToInt();

        var api = await employee.ApiAsync(new DeleteBooking { Id = id });
        Assert.That(api.Error?.ErrorCode, Is.EqualTo("Forbidden"));

        await manager.DeleteAsync(new DeleteBooking { Id = id });
        Assert.That((await employee.GetAsync(new QueryBookings { Id = id })).Results, Is.Empty);
    }
}
