using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using KillerPDF.Controls;
using KillerPDF.Services;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using Xunit;

namespace KillerPDF.Tests
{
    // Push buttons in a form: what a press may do, what it never does, and what a reset leaves behind.
    public class FormButtonTests
    {
        private static PdfFormButtonStep Step(PdfFormButtonStepKind kind, int? page = null) => new(kind, "x") { PageIndex = page };

        [Fact]
        public void AButtonWithAScriptInItDoesNothingAtAll()
        {
            PdfFormButtonStep reset = Step(PdfFormButtonStepKind.ResetForm), script = Step(PdfFormButtonStepKind.Unsupported);

            Assert.Equal([reset], FormButtons.ToRun([reset])!);
            Assert.Null(FormButtons.ToRun([script]));
            Assert.Null(FormButtons.ToRun([reset, script]));
            Assert.Empty(FormButtons.ToRun([])!);
        }

        // One press opens one address. A file could chain dozens.
        [Fact]
        public void AButtonThatOpensSeveralAddressesOpensNone()
        {
            PdfFormButtonStep address = Step(PdfFormButtonStepKind.OpenUri);

            Assert.Equal([address], FormButtons.ToRun([address])!);
            Assert.Null(FormButtons.ToRun([address, address]));
        }

        [Theory]
        [InlineData(PdfFormButtonStepKind.NextPage, 1, 2)]
        [InlineData(PdfFormButtonStepKind.NextPage, 4, null)]
        [InlineData(PdfFormButtonStepKind.PreviousPage, 1, 0)]
        [InlineData(PdfFormButtonStepKind.PreviousPage, 0, null)]
        [InlineData(PdfFormButtonStepKind.FirstPage, 3, 0)]
        [InlineData(PdfFormButtonStepKind.LastPage, 1, 4)]
        [InlineData(PdfFormButtonStepKind.GoToPage, 0, 3)]
        [InlineData(PdfFormButtonStepKind.ResetForm, 1, null)]
        public void APageButtonGoesFromThePageItIsOn(PdfFormButtonStepKind kind, int from, int? to) =>
            Assert.Equal(to, FormButtons.PageAfter(Step(kind, 3), from, 5));

        // A name, a note, a box, a card, a country, a size and toppings. Only the country starts with something.
        private static byte[] Form() => new PdfDocumentBuilder()
            .AddPage(400, 400, new PdfContentStreamBuilder())
            .AddTextField(0, "name", 20, 340, 200, 20)
            .AddTextField(0, "note", 20, 310, 200, 20)
            .AddCheckBox(0, "agree", 20, 280, 15, 15)
            .AddRadioGroup("card", [new PdfRadioButtonOption(0, 20, 250, 15, 15, "Visa"), new PdfRadioButtonOption(0, 50, 250, 15, 15, "Debit")])
            .AddComboBox(0, "country", 20, 220, 150, 20, ["Norway", "Japan"], "Norway")
            .AddComboBox(0, "size", 200, 220, 150, 20, ["Small", "Large"])
            .AddListBox(0, "topping", 20, 150, 150, 50, ["Olives", "Onion"])
            .Build();

        private static readonly PdfEngineIntegration.FormEdits Filled = new(
            new Dictionary<string, string> { ["name"] = "Alex", ["note"] = "keep me" },
            new Dictionary<string, string> { ["country"] = "Japan", ["size"] = "Large", ["topping"] = "Onion" },
            new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, bool> { ["agree"] = true },
            new Dictionary<string, string> { ["card"] = "/Visa" }, new Dictionary<string, double>());

        private static Dictionary<string, string> Saved(string path) =>
            PdfFormWidgetReader.ReadPage(PdfDocument.Open(File.ReadAllBytes(path)), 0)
                .GroupBy(w => w.FieldName).ToDictionary(g => g.Key, g => g.First().Value.TrimStart('/'));

        // The builder gives every list a default. Without them, as in many real forms, a reset leaves nothing.
        [Theory]
        [InlineData(true, "Norway", "Small", "Olives")]
        [InlineData(false, "", "", "")]
        public void AResetGivesFieldsTheirDefaultsAndTheSaveWritesThem(bool defaults, string country, string size, string topping)
        {
            string path = Path.Combine(Path.GetTempPath(), $"kp-reset-{Guid.NewGuid():N}.pdf");
            try
            {
                string form = System.Text.Encoding.Latin1.GetString(Form());
                File.WriteAllBytes(path, System.Text.Encoding.Latin1.GetBytes(defaults ? form : form.Replace("/DV ", "/XV ")));
                PdfEngineIntegration.ApplyFormValues(path, Filled);
                var saved = Saved(path);
                Assert.Equal(["Alex", "Yes", "Visa", "Japan", "Large", "Onion"],
                    new[] { "name", "agree", "card", "country", "size", "topping" }.Select(name => saved[name]));

                PdfEngineIntegration.ApplyFormValues(path, PdfEngineIntegration.FormDefaults(
                    PdfDocument.Open(File.ReadAllBytes(path)), ["name", "agree", "card", "country", "size", "topping"]));

                saved = Saved(path);
                Assert.Equal("", saved["name"]);
                Assert.Equal("keep me", saved["note"]);
                Assert.Contains(saved["agree"], new[] { "", "Off" });
                Assert.Contains(saved["card"], new[] { "", "Off" });
                Assert.Equal(country, saved["country"]);
                Assert.Equal(size, saved["size"]);
                Assert.Equal(topping, saved["topping"]);
            }
            finally { File.Delete(path); }
        }

        // What is typed elsewhere after a reset stays when the reset is taken back.
        [Fact]
        public void TakingAResetBackTouchesOnlyItsOwnFields()
        {
            var now = new Dictionary<string, string> { ["name"] = "", ["fresh"] = "", ["note"] = "typed later" };
            var before = new Dictionary<string, string> { ["name"] = "Alex", ["note"] = "old" };

            FormButtons.Put(now, before, ["name", "fresh"]);

            Assert.Equal("Alex", now["name"]);
            Assert.False(now.ContainsKey("fresh"));
            Assert.Equal("typed later", now["note"]);
        }

        [Fact]
        public void ScreenReadersFindANamedButtonTheyCanPress() => OnSta(() =>
        {
            int pressed = 0;
            var button = new FormPushButton(() => pressed++);
            AutomationProperties.SetName(button, "Clear the form");
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(button);

            Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
            Assert.Equal("Clear the form", peer.GetName());
            Assert.True(peer.IsKeyboardFocusable());
            Assert.Equal(0, pressed);
            Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
            Assert.Equal(1, pressed);
        });

        [Fact]
        public void AButtonWithNothingToDoIsNoTabStop() => OnSta(() =>
        {
            var button = new FormPushButton(null);
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(button);

            Assert.False(button.Focusable);
            Assert.Null(peer.GetPattern(PatternInterface.Invoke));
        });

        private static void OnSta(Action test)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { test(); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The STA test timed out.");
            if (failure is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
