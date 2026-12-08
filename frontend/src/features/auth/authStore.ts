'use client';

import { create } from 'zustand';
import type { AdminUserDto, UserDto } from '@/lib/api/types';

export type AuthRole = 'User' | 'Admin';

interface AuthState {
    accessToken: string | null;
    refreshToken: string | null;
    user: UserDto | AdminUserDto | null;
    role: AuthRole | null;
    isInitialized: boolean;

    setSession: (params: {
        accessToken: string;
        refreshToken: string;
        user: UserDto | AdminUserDto;
        role: AuthRole;
    }) => void;
    updateTokens: (accessToken: string, refreshToken: string) => void;
    updateUser: (user: UserDto | AdminUserDto) => void;
    clearSession: () => void;
    hydrateFromSessionStorage: () => void;
}

const REFRESH_STORAGE_KEY = 'rm_refresh_token';
const ROLE_STORAGE_KEY = 'rm_auth_role';
const USER_STORAGE_KEY = 'rm_auth_user';

export const useAuthStore = create<AuthState>((set) => ({
    accessToken: null,
    refreshToken: null,
    user: null,
    role: null,
    isInitialized: false,

    setSession: ({ accessToken, refreshToken, user, role }) => {
        if (typeof window !== 'undefined') {
            sessionStorage.setItem(REFRESH_STORAGE_KEY, refreshToken);
            sessionStorage.setItem(ROLE_STORAGE_KEY, role);
            sessionStorage.setItem(USER_STORAGE_KEY, JSON.stringify(user));
        }

        set({
            accessToken,
            refreshToken,
            user,
            role,
            isInitialized: true,
        });
    },

    updateTokens: (accessToken, refreshToken) => {
        if (typeof window !== 'undefined') {
            sessionStorage.setItem(REFRESH_STORAGE_KEY, refreshToken);
        }
        set({ accessToken, refreshToken });
    },

    updateUser: (user) => {
        if (typeof window !== 'undefined') {
            sessionStorage.setItem(USER_STORAGE_KEY, JSON.stringify(user));
        }
        set({ user });
    },

    clearSession: () => {
        if (typeof window !== 'undefined') {
            sessionStorage.removeItem(REFRESH_STORAGE_KEY);
            sessionStorage.removeItem(ROLE_STORAGE_KEY);
            sessionStorage.removeItem(USER_STORAGE_KEY);
        }

        set({
            accessToken: null,
            refreshToken: null,
            user: null,
            role: null,
            isInitialized: true,
        });
    },

    hydrateFromSessionStorage: () => {
        if (typeof window === 'undefined') return;

        const refreshToken = sessionStorage.getItem(REFRESH_STORAGE_KEY);
        const role = sessionStorage.getItem(ROLE_STORAGE_KEY) as AuthRole | null;
        const rawUser = sessionStorage.getItem(USER_STORAGE_KEY);

        let parsedUser: UserDto | AdminUserDto | null = null;
        if (rawUser) {
            try {
                parsedUser = JSON.parse(rawUser);
            } catch {
                parsedUser = null;
            }
        }

        set({
            refreshToken,
            role,
            user: parsedUser,
            isInitialized: true,
        });
    },
}));