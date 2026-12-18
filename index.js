/** Host half of @luorenjin/dsh-screenshot. All capture work is delegated to the native companion. */
import { createScreenshotHost } from './src/host/plugin.js';

export const inject = ['connection'];

export function apply(ctx) {
  createScreenshotHost(ctx);
}
