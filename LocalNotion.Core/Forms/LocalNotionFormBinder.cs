// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using Microsoft.Extensions.DependencyInjection;
using Sphere10.Framework;
using Sphere10.Framework.Application;
using Sphere10.Framework.Forms;
using Sphere10.Framework.Web.VisualRenderer.Forms;

namespace LocalNotion.Core;

/// <summary>
/// The binder of the forms in the pages of one repository. It adds the <c>notion</c> provider, which reads that repository's
/// databases, to the providers, shared rules and messages of the started Framework, or of the forms module alone when no Framework
/// with forms is started.
/// </summary>
public class LocalNotionFormBinder : FormBinder {

	private static readonly Lazy<IServiceProvider> OwnServices = new(() => new ServiceCollection().AddFormServices().BuildServiceProvider());

	private readonly NotionFormDataSourceProvider _notion;

	/// <summary>Creates the binder of a repository's forms.</summary>
	/// <param name="repository">
	/// The repository whose databases a form's <c>notion</c> sources name, or null for a projection without one, which reports such a
	/// source as unregistered.
	/// </param>
	public LocalNotionFormBinder(ILocalNotionRepository repository)
		: this(repository, Services) {
	}

	private LocalNotionFormBinder(ILocalNotionRepository repository, IServiceProvider services)
		: base(services, services.GetRequiredService<FormMessages>()) {
		_notion = repository is null ? null : new NotionFormDataSourceProvider(repository);
	}

	// The services of the started Framework when it registered the forms module, which ModuleConfiguration does, and otherwise the
	// module's own.
	private static IServiceProvider Services
		=> Sphere10Framework.Instance.IsStarted && Sphere10Framework.Instance.ServiceProvider.GetService<FormMessages>() is not null
			? Sphere10Framework.Instance.ServiceProvider
			: OwnServices.Value;

	/// <inheritdoc />
	protected override IFormDataSourceProvider GetDataSourceProvider(string name)
		=> name == NotionFormDataSourceProvider.ProviderName ? _notion : base.GetDataSourceProvider(name);
}
