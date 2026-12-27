// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Microsoft.Extensions.DependencyInjection;
using Sphere10.Framework.Application;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework.Web.VisualRenderer.Forms;

namespace LocalNotion.Core;

/// <summary>
/// Registers Local Notion's content library with the started Sphere10 Framework. Its website themes go in front of the renderer's built-in ones,
/// and the forms module draws the forms that pages declare. A host adds it after the renderer's module, as the command line does.
/// </summary>
public class ModuleConfiguration : ModuleConfigurationBase {

	/// <summary>Puts the website themes in front of the theme provider chain and registers the forms module.</summary>
	public override void RegisterComponents(IServiceCollection services) {
		services.AddThemeProvider(next => new CMSThemeProvider(next));
		services.AddFormServices();
	}
}
