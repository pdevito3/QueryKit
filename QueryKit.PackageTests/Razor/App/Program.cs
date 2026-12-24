using App;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QueryKit;
using QueryKit.Generator.Tests;
using Shared;

#if REPAIRED
[assembly: QueryKitType(typeof(global::App.Order))]
[assembly: QueryKitType(typeof(global::App.Line))]
#endif

await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
Console.WriteLine(await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<Grid>()).ToHtmlString()));

Ticket[] tickets = [new() { Size = 3 }];
Console.WriteLine($"tickets {tickets.ApplyQueryKitFilter("Size == 3").Count()}");
Probe.Filter(tickets, "Size", "==", 3);
Probe.Filter([new Order()], "Id", "==", 1);
Probe.Filter([new Line()], "Id", "==", 1);
Probe.Filter([new Invoice()], "Id", "==", 1);

namespace App
{
    public class Order
    {
        public int Id { get; set; } = 1;
    }

    public class Line
    {
        public int Id { get; set; } = 1;
    }

    public partial class Ticket : ObservableObject
    {
        [ObservableProperty]
        public partial int Size { get; set; }

#if !REPAIRED
        [ObservableProperty]
        private int _weight;
#endif
    }
}
