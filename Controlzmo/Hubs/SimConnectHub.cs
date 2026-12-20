using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SimConnectzmo;
using System.Net.Http;

namespace Controlzmo.Hubs
{
    // server to client messages
    public partial interface IControlzmoHub
    {
        public Task SetFromSim(string name, object? value);
        public Task SetColour(string name, string? fg = null, string? bg = null);
        public Task UpdateLandingRate(int? fpm, int? agl, string colour);
        public Task Toast(string id, string text);
    }

    public partial class ControlzmoHub : Hub<IControlzmoHub>
    {
        private readonly SimConnectHolder holder;
        private readonly ILogger<ControlzmoHub> _logger;
        private readonly IDictionary<string, ISettable> settables;
        private readonly HttpClient httpClient = new HttpClient();

        public ControlzmoHub(IServiceProvider serviceProvider)
        {
            holder = serviceProvider.GetRequiredService<SimConnectHolder>();
            _logger = serviceProvider.GetRequiredService<ILogger<ControlzmoHub>>();

            settables = serviceProvider
                .GetServices<ISettable>()
                .ToDictionary(settable => settable.GetId(), settable => settable);
        }

        public async Task SendAll()
        {
            _logger.LogInformation("Triggering initial data requests");
            holder.SimConnect?.TriggerInitialRequests();
            await Task.CompletedTask;
        }

        public async Task SetInSim(string item, JsonElement value)
        {
            ExtendedSimConnect? simConnect = holder.SimConnect;
            if (simConnect == null)
            {
                _logger.LogError($"Can't set {item} to {value}; no SimConnection");
//                return;
            }

            ISettable rawSettable = settables[item];
            var typedValue = JsonSerializer.Deserialize(value.GetRawText(), rawSettable.GetValueType());
            _logger.LogDebug($"Setting {item} to {typedValue}");
            rawSettable.SetInSim(simConnect!, typedValue);

            await Task.CompletedTask;
        }

        public async Task ResetFsltl()
        {
            using var response = await httpClient.GetAsync("http://localhost:42888/reset");
            _logger.LogInformation($"FSLTL reset resulted in {response.StatusCode}");
        }
    }
}
