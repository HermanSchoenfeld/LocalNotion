// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AngleSharp.Html.Parser;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Application;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework.Data.Forms;
using Sphere10.Framework.Web.VisualRenderer.Forms;

namespace LocalNotion.Core.Tests;

// The renderer names a File and Local Notion a Page, so the ones meant here are named.
using File = System.IO.File;
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;

/// <summary>
/// A JSON or XML code block captioned {FORM} is the definition of a form, which the page draws with the forms module and posts to the
/// website's forms service. A definition that cannot be used stays the code its author wrote, and a list can come from a database
/// that the repository holds.
/// </summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class FormProjectionTests {

	private const string Enquiry = """
		{ "name": "enquiry", "title": "Enquiry", "sections": [ { "fields": [
		  { "type": "textBox", "id": "Name", "label": "Name", "required": true },
		  { "type": "emailBox", "id": "Email", "label": "Email", "required": true } ] } ] }
		""";

	/// <summary>A JSON or XML block captioned {FORM} becomes the form it declares, which posts to the website's forms service.</summary>
	[TestCase("json", Enquiry)]
	[TestCase("xml", """<Form name="enquiry" title="Enquiry"><Section><Fields><TextBox id="Name" label="Name" required="true" /><EmailBox id="Email" label="Email" required="true" /></Fields></Section></Form>""")]
	public void AFormBlockBecomesTheFormItDeclares(string language, string definition) {
		var form = (FormView)Project(Code(language, definition, "{FORM}"), "https://forms.example.test/").Children.Single();
		Assert.That(form.Name, Is.EqualTo("enquiry"));
		Assert.That(form.Action, Is.EqualTo("https://forms.example.test/api/forms/v1/enquiry/submissions"));
		Assert.That(form.Hash, Is.EqualTo(FormMarkup.Read(definition).GetHash()));
		Assert.That(form.Children.OfType<FormSectionView>().Single().Children.OfType<FieldView>().Select(field => field.Name),
			Is.EqualTo(new[] { "Name", "Email" }));

		// The page holds a real form that posts there, with the forms runtime.
		var result = new HtmlRenderer()
			.Render(Project(Code(language, definition, "{FORM}"), "https://forms.example.test"), new RenderOptions { AssetBaseUrl = "assets" });
		var body = new HtmlParser().ParseDocument(result.Html).QuerySelector("form.ln-form-body");
		Assert.That(body.GetAttribute("action"), Is.EqualTo("https://forms.example.test/api/forms/v1/enquiry/submissions"));
		Assert.That(result.Assets.Select(asset => asset.RelativePath), Has.Some.EndsWith("forms.js"));
	}

	/// <summary>
	/// A website with a captcha site key shows a captcha on a form written without one, and its page still posts the hash of the definition as
	/// it was written, which the service holds under the form's name.
	/// </summary>
	[TestCase("json", Enquiry)]
	[TestCase("xml", """<Form name="enquiry" title="Enquiry"><Section><Fields><TextBox id="Name" label="Name" required="true" /><EmailBox id="Email" label="Email" required="true" /></Fields></Section></Form>""")]
	public void ACaptchaTheWebsiteAddsKeepsTheHashOfTheDefinition(string language, string definition) {
		// The website names the service and its captcha key, and the form has no captcha of its own.
		var page = Project(Code(language, definition, "{FORM}"), "https://forms.example.test", "site-key");
		var form = (FormView)page.Children.Single();
		Assert.That(form.SubmitCaptcha?.SiteKey, Is.EqualTo("site-key"));

		// The captcha changes the hash of the form, so a page that posted the hash of the form it drew would not match the service's.
		var written = FormMarkup.Read(definition);
		Assert.That(written.WithCaptcha().GetHash(), Is.Not.EqualTo(written.GetHash()));

		// The drawn page shows the captcha and posts, with the answers, the hash of the definition as it was written.
		var document = new HtmlParser().ParseDocument(new HtmlRenderer().Render(page, new RenderOptions { AssetBaseUrl = "assets" }).Html);
		var body = document.QuerySelector("form.ln-form-body");
		Assert.That(body.GetAttribute("action"), Is.EqualTo("https://forms.example.test/api/forms/v1/enquiry/submissions"));
		Assert.That(body.GetAttribute("data-ln-form-hash"), Is.EqualTo(written.GetHash()));
		Assert.That(document.QuerySelector("[data-sitekey='site-key']"), Is.Not.Null);
	}

	/// <summary>
	/// A form that asks for a signature draws a box to sign in, posts as multipart, and its page loads the signature script and stylesheet
	/// beside the forms runtime, which the website writes with its other files.
	/// </summary>
	[TestCase("json", """
		{ "name": "job", "title": "Job sheet", "sections": [ { "fields": [
		  { "type": "textBox", "id": "Name", "label": "Name" },
		  { "type": "signatureBox", "id": "Signature", "label": "Customer signature", "required": true } ] } ] }
		""")]
	[TestCase("xml", """<Form name="job" title="Job sheet"><Section><Fields><TextBox id="Name" label="Name" /><SignatureBox id="Signature" label="Customer signature" required="true" /></Fields></Section></Form>""")]
	public void ASignatureIsABoxToSignInWithItsScript(string language, string definition) {
		var result = new HtmlRenderer()
			.Render(Project(Code(language, definition, "{FORM}"), "https://forms.example.test"), new RenderOptions { AssetBaseUrl = "assets" });
		var document = new HtmlParser().ParseDocument(result.Html);
		var body = document.QuerySelector("form.ln-form-body");
		Assert.That(body.GetAttribute("enctype"), Is.EqualTo("multipart/form-data"));
		var box = body.QuerySelector("[data-ln-form-field='Signature'] [data-ln-form-pad]");
		Assert.That(box, Is.Not.Null);
		Assert.That(box.QuerySelector("canvas"), Is.Not.Null);
		Assert.That(box.QuerySelector("input[type=file]").GetAttribute("name"), Is.EqualTo("Signature"));
		Assert.That(document.QuerySelectorAll("script[src$='/resources/forms/signature.js']").Length, Is.EqualTo(1));
		Assert.That(document.QuerySelectorAll("link[href$='/resources/forms/signature.css']").Length, Is.EqualTo(1));
		Assert.That(result.Assets.Select(asset => asset.RelativePath), Has.Some.EndsWith("signature.js").And.Some.EndsWith("signature.css").And.Some.EndsWith("forms.js"));
	}

	/// <summary>A website that names no forms service draws its forms as previews that cannot be sent.</summary>
	[Test]
	public void WithoutAServiceAFormIsAPreview() {
		var form = (FormView)Project(Code("json", Enquiry, "{FORM}"), null).Children.Single();
		Assert.That(form.Action, Is.Null);
		var html = new HtmlRenderer().Render(Project(Code("json", Enquiry, "{FORM}"), null)).Html;
		Assert.That(new HtmlParser().ParseDocument(html).QuerySelector("button[type=submit]").HasAttribute("disabled"), Is.True);
	}

	/// <summary>Only the exact caption on a JSON or XML block declares a form, and a definition that cannot be used stays the code.</summary>
	[TestCase("json", Enquiry, "{form}")]
	[TestCase("json", Enquiry, "Form")]
	[TestCase("javascript", Enquiry, "{FORM}")]
	[TestCase("json", "{ not json", "{FORM}")]
	[TestCase("json", """{ "name": "f", "sections": [ { "fields": [ { "type": "textBox" } ] } ] }""", "{FORM}")]
	[TestCase("json", """{ "name": "f", "dataSources": [ { "name": "D", "provider": "notion", "source": "Nowhere" } ], "sections": [ { "fields": [ { "type": "dropDownList", "id": "D", "dataSource": "D" } ] } ] }""", "{FORM}")]
	public void OtherBlocksStayCode(string language, string definition, string caption) {
		var node = Project(Code(language, definition, caption), "https://forms.example.test").Children.Single();
		Assert.That(node, Is.TypeOf<Sphere10.Framework.Web.VisualRenderer.CodeBlock>());
		Assert.That(((Sphere10.Framework.Web.VisualRenderer.CodeBlock)node).Code, Is.EqualTo(definition));
	}

	/// <summary>A form's list can be the rows of a database the repository holds, named by its title, with the properties it names.</summary>
	[Test]
	public void AListCanComeFromADatabase() {
		// A database of two services, each with a slug.
		var repository = Repository(out var resource);
		AddServices(repository);

		// The drop-down lists the rows by name with their slugs as values, and the title stands in for a property a row lacks.
		var definition = """
			{ "name": "f", "dataSources": [ { "name": "Services", "provider": "notion", "source": "services", "valueField": "Slug", "textField": "Name" },
			                                 { "name": "Titles", "provider": "notion", "source": "Services", "valueField": "Missing" } ],
			  "sections": [ { "fields": [ { "type": "dropDownList", "id": "Service", "label": "Service", "dataSource": "Services" },
			                              { "type": "radioList", "id": "Title", "label": "Title", "dataSource": "Titles" } ] } ] }
			""";
		var form = (FormView)Project(repository, resource, Code("json", definition, "{FORM}"), null).Children.Single();
		var choices = form.Children.OfType<FormSectionView>().Single().Children.OfType<ChoiceView>().ToArray();
		Assert.That(choices[0].Options.Select(option => $"{option.Value}={option.Text}"), Is.EqualTo(new[] { "web=Websites", "apps=Applications" }));
		Assert.That(choices[1].Options.Select(option => option.Value), Is.EqualTo(new[] { "Websites", "Applications" }));
	}

	/// <summary>The plain text of a page lists the labels of its form, without a repository.</summary>
	[Test]
	public void AFormHasPlainText() {
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		var block = Code("json", Enquiry, "{FORM}");
		var document = new NotionRenderModelBuilder(new UnavailableRepository()).Build(
			resource, Graph(page.Id, Graph(block.Id)), Objects(page, block), purpose: ProjectionPurpose.Text
		);
		var text = new TextRenderer().Render(document);
		Assert.That(text, Does.Contain("Name *").And.Contain("Email *"));
	}

	/// <summary>
	/// Writes a page of the website theme that holds a form, with the files of its themes beside it, into the folder that
	/// LOCALNOTION_FORMS_DEMO_DIRECTORY names, for reviewing the form in a browser. The form posts to the service that
	/// LOCALNOTION_FORMS_DEMO_ENDPOINT names, and its list of services comes from a database of the repository.
	/// </summary>
	[Test]
	[Explicit("Writes a page for review")]
	public void WriteAFormInTheWebsiteTheme() {
		var directory = Environment.GetEnvironmentVariable("LOCALNOTION_FORMS_DEMO_DIRECTORY");
		Assume.That(directory, Is.Not.Null.And.Not.Empty);
		const string definition = """
			{ "name": "contact", "title": "Talk to us", "description": "Tell us about your project and we will reply within a day.",
			  "dataSources": [ { "name": "Services", "provider": "notion", "source": "Services", "valueField": "Slug", "textField": "Name" } ],
			  "sections": [ { "type": "section", "title": "About you", "fields": [
			      { "type": "columns", "fields": [
			        { "type": "textBox", "id": "FirstName", "label": "First name", "required": true },
			        { "type": "textBox", "id": "LastName", "label": "Last name", "required": true } ] },
			      { "type": "emailBox", "id": "Email", "label": "Email", "required": true },
			      { "type": "dropDownList", "id": "Service", "label": "Service", "dataSource": "Services", "required": true, "placeholder": "Choose a service" } ] },
			    { "type": "section", "title": "Your project", "fields": [
			      { "type": "textBox", "id": "Brief", "label": "Brief", "multiline": true, "required": true, "rules": [ { "type": "length", "min": 20 } ] },
			      { "type": "checkBox", "id": "Newsletter", "label": "Send me the newsletter" } ] } ],
			  "submit": { "text": "Send enquiry", "message": "Thank you. We will be in touch.", "keepDraft": true } }
			""";
		var repository = Repository(out var resource);
		AddServices(repository);
		var endpoint = Environment.GetEnvironmentVariable("LOCALNOTION_FORMS_DEMO_ENDPOINT");
		var document = Project(repository, resource, Code("json", definition, NotionRenderModelBuilder.FormCaption), endpoint);
		var introduction = new Paragraph { Content = ["A page of the website with a form."] };
		document = document with { Title = "Contact", Themes = ["cms"], Children = [introduction, .. document.Children] };
		var result = new HtmlRenderer().Render(document, new RenderOptions { AssetBaseUrl = "assets", ThemeHosting = ThemeHosting.Local });
		foreach (var asset in result.Assets) {
			var path = Path.Combine(directory, "assets", asset.RelativePath.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, asset.Content.ToArray());
		}
		Directory.CreateDirectory(directory);
		File.WriteAllText(Path.Combine(directory, "index.html"), result.Html);
		TestContext.Out.WriteLine(Path.Combine(directory, "index.html"));
	}

	// Adds a database titled Services, of two rows with a Name and a Slug, to a repository.
	private static void AddServices(FixtureRepository repository) {
		var database = new LocalNotionDatabase { ID = Guid.NewGuid().ToString(), Title = "Services", Name = "services" };
		var rows = new[] { ("Websites", "web"), ("Applications", "apps") }.Select(row => new Page {
			Id = Guid.NewGuid().ToString(),
			Properties = new Dictionary<string, PropertyValue> {
				["Name"] = new TitlePropertyValue { Title = [Run(row.Item1)] },
				["Slug"] = new RichTextPropertyValue { RichText = [Run(row.Item2)] }
			}
		}).ToArray();
		repository.ResourceMap[database.ID] = database;
		repository.GraphMap[database.ID] = new NotionObjectGraph {
			ObjectID = database.ID,
			Children = rows.Select(row => new NotionObjectGraph { ObjectID = row.Id }).ToArray()
		};
		foreach (var row in rows)
			repository.ObjectMap[row.Id] = row;
	}

	// The page that holds one block, in a repository of its own, projected for a website with the given forms service and captcha key.
	private static VisualPage Project(LocalNotion.Core.CodeBlock block, string endpoint, string siteKey = null) {
		var repository = Repository(out var resource);
		return Project(repository, resource, block, endpoint, siteKey);
	}

	// The page that holds one block, projected for a website with the given forms service and captcha key.
	private static VisualPage Project(FixtureRepository repository, LocalNotionPage resource, LocalNotion.Core.CodeBlock block, string endpoint, string siteKey = null) {
		var page = new Page { Id = resource.ID };
		var builder = new NotionRenderModelBuilder(repository) { FormEndpoint = endpoint, FormSiteKey = siteKey };
		return builder.Build(resource, Graph(page.Id, Graph(block.Id)), Objects(page, block), Path.GetTempPath());
	}

	private static FixtureRepository Repository(out LocalNotionPage resource) {
		var repository = new FixtureRepository(new PathResolver(Path.GetTempPath(), new LocalNotionPathProfile()));
		resource = Resource();
		repository.ResourceMap[resource.ID] = resource;
		return repository;
	}

	private static LocalNotion.Core.CodeBlock Code(string language, string code, string caption)
		=> new() { Id = Guid.NewGuid().ToString("N"), Code = new() { Language = language, RichText = [Run(code)], Caption = [Run(caption)] } };

	private static LocalNotionPage Resource()
		=> new() { ID = Guid.NewGuid().ToString("N"), Title = "Page", Name = "page", CreatedOn = new DateTime(2026, 1, 1), LastEditedOn = new DateTime(2026, 1, 2) };

	private static NotionObjectGraph Graph(string id, params NotionObjectGraph[] children) => new() { ObjectID = id, Children = children };

	private static RichTextText Run(string text) => new() { PlainText = text, Text = new() { Content = text } };

	private static Dictionary<string, IObject> Objects(params IObject[] objects) => objects.ToDictionary(item => item.Id);
}
