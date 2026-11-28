using A2UI.Renderer.Blazor.Tests;

var failures = await BlazorAdapterTests.RunAsync();
return failures == 0 ? 0 : 1;