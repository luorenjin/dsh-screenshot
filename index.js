/** Host half of @luorenjin/dsh-screenshot. All capture work is delegated to the native companion. */
import { createScreenshotHost } from './src/host/plugin.js';

// DSH 0.3.0-rc.4 registers RPC channels through the WebServer provider. Wait for both services
// before applying, otherwise connection.rpc.handle throws "RPC channels require a WebServer"
// during startup and the client only sees RPC_DISCONNECTED.
export const inject = ['connection', 'webServer'];

export function apply(ctx) {
  createScreenshotHost(ctx);
}
