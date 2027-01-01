import { api } from '../../api/client'

export interface CrewMember {
  id: string
  name: string
  nickname: string | null
}

export async function getCrewMembers(signal?: AbortSignal): Promise<CrewMember[]> {
  const response = await api.get<CrewMember[]>('/crew-members', { signal })
  return response.data
}

/** The nickname tells apart two members with the same name. */
export function formatCrewMember({ name, nickname }: CrewMember): string {
  return nickname ? `${name} (${nickname})` : name
}
