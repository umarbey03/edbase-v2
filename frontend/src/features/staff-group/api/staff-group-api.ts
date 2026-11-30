import { http } from '@/shared/api'

/** Ustozlar guruhining tinglovchisi (server: `StaffGroupMemberDto`). */
export interface StaffGroupMemberDto {
  userId: number
  fullName: string
  role: string
  addedAt: string
}

const url = (groupId: number): string => `/api/v1/groups/${groupId}/staff-members`

export function fetchStaffMembers(groupId: number, options?: { signal?: AbortSignal }): Promise<StaffGroupMemberDto[]> {
  return http.get<StaffGroupMemberDto[]>(url(groupId), { signal: options?.signal })
}

export function fetchStaffCandidates(
  groupId: number,
  search: string,
  options?: { signal?: AbortSignal },
): Promise<StaffGroupMemberDto[]> {
  return http.get<StaffGroupMemberDto[]>(`${url(groupId)}/candidates`, {
    query: search.trim().length > 0 ? { search: search.trim() } : undefined,
    signal: options?.signal,
  })
}

export function addStaffMember(groupId: number, userId: number): Promise<StaffGroupMemberDto> {
  return http.post<StaffGroupMemberDto>(url(groupId), { userId })
}

export function removeStaffMember(groupId: number, userId: number): Promise<void> {
  return http.delete<void>(`${url(groupId)}/${userId}`)
}
