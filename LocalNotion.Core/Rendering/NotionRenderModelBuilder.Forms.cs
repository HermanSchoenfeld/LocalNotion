// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using Sphere10.Framework;
using Sphere10.Framework.Forms;
using Sphere10.Framework.Web.VisualRenderer.Forms;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core;

// Forms that a page declares in a JSON or XML code block captioned {FORM}, drawn by the forms module and posted to the site's forms
// service.
public sealed partial class NotionRenderModelBuilder {

	/// <summary>The caption that makes a JSON or XML code block the definition of a form.</summary>
	public const string FormCaption = "{FORM}";

	private FormPreparer _formPreparer;

	/// <summary>
	/// The address of the forms service that the forms of the pages post to, such as <c>https://forms.example.com</c>, which a website
	/// sets in the <c>forms_endpoint</c> code block of its Internal page. Without one a form is drawn as a preview that cannot be sent.
	/// </summary>
	public string FormEndpoint { get; set; }

	/// <summary>The captcha site key of the forms service, which a website sets in the <c>forms_site_key</c> code block of its Internal page.</summary>
	public string FormSiteKey { get; set; }

	private FormPreparer FormPreparer => _formPreparer ??= new FormPreparer(new LocalNotionFormBinder(_repository));

	// Whether a code block declares a form.
	private static bool IsForm(LocalNotion.Core.CodeBlock blockValue)
		=> blockValue.Code?.Language is "json" or "xml" && Plain(blockValue.Code.Caption).Trim() == FormCaption;

	// The form a code block declares, or null when its definition cannot be read or bound, which is reported and leaves the block as code.
	private FormView MapForm(ProjectionContext context, string definitionText) {
		try {
			// A form posts to the service only when the website names one and the form names itself.
			var definition = FormMarkup.Read(definitionText);
			var options = new FormViewOptions { CaptchaSiteKey = FormSiteKey?.Trim().ToNullWhenWhitespace() };
			if (!string.IsNullOrWhiteSpace(FormEndpoint) && !string.IsNullOrWhiteSpace(definition.Name)) {
				var address = $"{FormEndpoint.Trim().TrimEnd('/')}/api/forms/v1/{Uri.EscapeDataString(definition.Name)}";
				options = options with { Action = address + "/submissions", SourceUrl = address + "/sources/{Name}" };
			} else if (!string.IsNullOrWhiteSpace(FormEndpoint))
				_logger?.Warning($"A form on '{context.Resource.Title}' has no name, so it is drawn as a preview that cannot be sent");
			return FormPreparer.Prepare(definition, new FormBindContext { Mode = FormMode.New }, options);
		} catch (Exception error) {
			_logger?.Warning($"The form on '{context.Resource.Title}' is shown as code because its definition cannot be used: {error.Message}");
			return null;
		}
	}
}
