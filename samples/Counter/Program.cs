// The counter: a window with a button that counts its clicks, as
// samples/Counter.Raw and mitsuami's counter.c have it on the C API.

using Mitsuamia;

Application.Run("com.example.Counter", "Counter", () =>
{
    var clicks = 0;
    var label = new TextBlock("Not clicked yet");
    var button = new Button("Click me");
    button.Clicked += () => label.Text = $"Clicked {++clicks} times";

    _ = new Window("Counter", new(320, 0), WindowSizing.FitContentHeight)
    {
        Content = new Column(label, button) { Gap = Spacing.Md, Padding = Spacing.Lg },
    };
});
