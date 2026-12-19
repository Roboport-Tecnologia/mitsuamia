// Every example in one window, as mitsuami's Rust showcase (examples/showcase)
// has them: the window's sidebar lists the examples, and the page chosen beside
// it is built with Mitsuamia. Leaving a page destroys it, and the page keeps
// nothing once it's gone.
//
//   SHOWCASE_PAGE=<title>       start on that page
//   SHOWCASE_CAPTURE=<folder>   show each page in turn, write it to
//                               <folder>/NN.png, and quit
//   SHOWCASE_EXIT_AFTER=<ms>    end the app then, as Quit does

using Mitsuamia;
using Showcase;

// Every extension the library has: the platform's native tweaks and views,
// its GPU surfaces' handles, extras' widgets.
var options = new ApplicationOptions
{
    Id = "br.com.roboport.mitsuami.CsShowcase",
    Name = "mitsuami C# showcase",
    Extensions = [.. Application.Extensions.Select(x => x.Name)],
};
Application.Run(options, () => _ = new Shell());
