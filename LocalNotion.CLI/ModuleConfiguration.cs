// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.CLI;


public class ModuleConfiguration : Sphere10.Framework.Application.ModuleConfiguration {

	public override int Priority => int.MinValue; // last to execute

	public override void RegisterComponents(IServiceCollection serviceCollection) {
		// LocalNotion enables no usage record or help, so it keeps no encrypted usage data and needs no application secret.
		base.RegisterComponents(serviceCollection);
		if (!serviceCollection.HasImplementationFor<IUserInterfaceServices>())
			serviceCollection.AddSingleton<IUserInterfaceServices, ConsoleApplicationUserInterfaceServices>();

	}

}
