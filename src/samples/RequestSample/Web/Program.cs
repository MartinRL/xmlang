using Emlang;
using RequestSample.Domain;
using Xmlang;

var builder = WebApplication.CreateBuilder(args);

// The two specs, read through the library as it stands in this repository (a project
// reference): the Event Model as data (elements, types, lifecycle, invariants), and the
// Experience Model. Nothing below is generated from them; the decider in Domain/ is written
// by hand in the shape a generator derives.
var specs = Path.Combine(AppContext.BaseDirectory, "Specs");
var em = EmParser.Parse(File.ReadAllText(Path.Combine(specs, "time-off.em.yaml")));
var xm = XmParser.Parse(File.ReadAllText(Path.Combine(specs, "time-off.xm.yaml")));

Console.WriteLine($"✓ Event model: {em.Elements.Count} elements; Request is {string.Join(" | ", em.Lifecycle("Request")!.Positions)}");
foreach (var invariant in em.Model("Request")!.Invariants)
    Console.WriteLine($"  invariant \"{invariant.Sentence}\": {string.Join(" and ", invariant.Holds.Select(h => h.Text))}");
Console.WriteLine($"✓ Experience model: {xm.Surfaces.Count} surfaces");

// In-memory event store: one list of events per request.
var requests = new Dictionary<Guid, List<RequestEvent>>();

var app = builder.Build();

RequestState Fold(Guid id) =>
    requests.TryGetValue(id, out var events) ? events.Aggregate(RequestState.Initial, Decider.Evolve) : RequestState.Initial;

// A command on a request: fold, decide, append. A rejection is answered by its name; on a
// request that does not exist the guard answers RequestNotFound before any body runs.
IResult Decide(Guid id, RequestCommand command)
{
    var result = Decider.Decide(Fold(id), command, DateTimeOffset.UtcNow);
    if (!result.IsSuccess)
        return Results.BadRequest(new { rejection = result.AsError!.GetType().Name });

    requests[id].AddRange(result.AsSuccess!);
    return Results.Ok(new { phase = Fold(id).Phase.ToString() });
}

app.MapPost("/requests", (SubmitRequest command) =>
{
    var result = Decider.Decide(RequestState.Initial, command, DateTimeOffset.UtcNow);
    if (!result.IsSuccess)
        return Results.BadRequest(new { rejection = result.AsError!.GetType().Name });

    var events = result.AsSuccess!;
    var requestId = ((Created)events[0]).RequestId;
    requests[requestId] = [.. events];
    return Results.Created($"/requests/{requestId}", new { requestId });
});

app.MapGet("/requests/{id}", (Guid id) =>
{
    if (!requests.ContainsKey(id))
        return Results.NotFound();

    var state = Fold(id);
    return Results.Ok(new { state, brokenInvariants = RequestInvariants.Broken(state) });
});

app.MapPost("/requests/{id}/assign", (Guid id, Guid managerId) => Decide(id, new AssignReviewer(id, managerId)));

app.MapPost("/requests/{id}/approve", (Guid id, Guid managerId) => Decide(id, new ApproveRequest(id, managerId)));

app.MapPost("/requests/{id}/reject", (Guid id, Guid managerId, string reason) => Decide(id, new RejectRequest(id, managerId, reason)));

app.Run();
