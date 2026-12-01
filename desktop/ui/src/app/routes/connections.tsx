import { ConnectionsHubPage } from '@/features/connections-hub';
import { tauriEngineClient } from '@/shared/api';

export default function Connections() {
  return <ConnectionsHubPage client={tauriEngineClient} />;
}
