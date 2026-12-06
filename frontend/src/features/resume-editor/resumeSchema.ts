import type {
    ResumeBlockKey,
    ResumeContent,
    ResumeEducationItem,
    ResumeExperienceItem,
} from '@/lib/api/types';

export const DEFAULT_BLOCKS_ORDER: ResumeBlockKey[] = [
    'personalInfo',
    'experience',
    'education',
    'skills',
];

export const COLOR_SCHEMES: Record<
    string,
    { label: string; accent: string; accentSoft: string; headerText: string }
> = {
    blue: {
        label: 'Класичний синій',
        accent: '#2563eb',
        accentSoft: '#eff6ff',
        headerText: '#1e3a8a',
    },
    slate: {
        label: 'Графітовий',
        accent: '#0f172a',
        accentSoft: '#f1f5f9',
        headerText: '#0f172a',
    },
    emerald: {
        label: 'Смарагдовий',
        accent: '#059669',
        accentSoft: '#ecfdf5',
        headerText: '#065f46',
    },
    amber: {
        label: 'Теплий бурштин',
        accent: '#b45309',
        accentSoft: '#fffbeb',
        headerText: '#78350f',
    },
};

export const FONT_FAMILIES: Record<string, { label: string; cssFont: string }> = {
    Inter: {
        label: 'Inter (Modern Sans)',
        cssFont: "'Inter', system-ui, -apple-system, sans-serif",
    },
    Georgia: {
        label: 'Georgia (Classic Serif)',
        cssFont: "Georgia, 'Times New Roman', serif",
    },
    Roboto: {
        label: 'Roboto (Clean)',
        cssFont: "'Roboto', system-ui, sans-serif",
    },
};

export const RESUME_SECTION_LABELS: Record<
    'uk' | 'en' | 'pl',
    {
        personalInfo: string;
        summary: string;
        experience: string;
        education: string;
        skills: string;
        present: string;
    }
> = {
    uk: {
        personalInfo: 'Контакти та профіль',
        summary: 'Про себе',
        experience: 'Досвід роботи',
        education: 'Освіта',
        skills: 'Навички',
        present: 'Дотепер',
    },
    en: {
        personalInfo: 'Contact & Profile',
        summary: 'Summary',
        experience: 'Work Experience',
        education: 'Education',
        skills: 'Skills',
        present: 'Present',
    },
    pl: {
        personalInfo: 'Kontakt i profil',
        summary: 'Podsumowanie',
        experience: 'Doświadczenie zawodowe',
        education: 'Wykształcenie',
        skills: 'Umiejętności',
        present: 'Obecnie',
    },
};

export function createEmptyResumeContent(): ResumeContent {
    return {
        personalInfo: {
            fullName: '',
            jobTitle: '',
            email: '',
            phone: '',
            location: '',
            summary: '',
        },
        experience: [],
        education: [],
        skills: [],
    };
}

function makeItemId(prefix: string, idx: number): string {
    return `${prefix}-${idx}-${Math.random().toString(36).slice(2, 7)}`;
}

export function normalizeResumeContent(raw: unknown): ResumeContent {
    const base = createEmptyResumeContent();
    if (!raw || typeof raw !== 'object') return base;

    const obj = raw as Record<string, unknown>;
    const pi = (obj.personalInfo ?? obj.PersonalInfo) as Record<string, unknown> | undefined;

    if (pi && typeof pi === 'object') {
        const rawName = String(pi.fullName ?? pi.FullName ?? '');
        base.personalInfo = {
            fullName: rawName === 'Чернетка резюме' ? '' : rawName,
            jobTitle: String(pi.jobTitle ?? pi.JobTitle ?? ''),
            email: String(pi.email ?? pi.Email ?? ''),
            phone: String(pi.phone ?? pi.Phone ?? ''),
            location: String(pi.location ?? pi.Location ?? ''),
            summary: String(pi.summary ?? pi.Summary ?? ''),
        };
    }

    const rawExp = obj.experience ?? obj.Experience;
    if (Array.isArray(rawExp)) {
        base.experience = rawExp
            .filter((item): item is Record<string, unknown> => Boolean(item && typeof item === 'object'))
            .map(
                (item, idx): ResumeExperienceItem => ({
                    id: String(item.id ?? makeItemId('exp', idx)),
                    company: String(item.company ?? item.Company ?? ''),
                    position: String(item.position ?? item.Position ?? ''),
                    startDate: String(item.startDate ?? item.StartDate ?? ''),
                    endDate: String(item.endDate ?? item.EndDate ?? ''),
                    isCurrent: Boolean(item.isCurrent ?? item.IsCurrent ?? false),
                    description: String(item.description ?? item.Description ?? ''),
                })
            );
    }

    const rawEdu = obj.education ?? obj.Education;
    if (Array.isArray(rawEdu)) {
        base.education = rawEdu
            .filter((item): item is Record<string, unknown> => Boolean(item && typeof item === 'object'))
            .map(
                (item, idx): ResumeEducationItem => ({
                    id: String(item.id ?? makeItemId('edu', idx)),
                    institution: String(item.institution ?? item.Institution ?? ''),
                    degree: String(item.degree ?? item.Degree ?? ''),
                    fieldOfStudy: String(item.fieldOfStudy ?? item.FieldOfStudy ?? ''),
                    startDate: String(item.startDate ?? item.StartDate ?? ''),
                    endDate: String(item.endDate ?? item.EndDate ?? ''),
                })
            );
    }

    const rawSkills = obj.skills ?? obj.Skills;
    if (Array.isArray(rawSkills)) {
        base.skills = rawSkills
            .map((s) => (typeof s === 'string' ? s.trim() : ''))
            .filter(Boolean);
    }

    return base;
}

export function normalizeBlocksOrder(
    raw: string[] | string | null | undefined
): ResumeBlockKey[] {
    let list: string[] = [];

    if (Array.isArray(raw)) {
        list = raw;
    } else if (typeof raw === 'string' && raw.trim()) {
        try {
            const parsed = JSON.parse(raw);
            if (Array.isArray(parsed)) {
                list = parsed.map(String);
            } else {
                list = raw.split(',').map((s) => s.trim());
            }
        } catch {
            list = raw.split(',').map((s) => s.trim());
        }
    }

    const valid = list.filter((k): k is ResumeBlockKey =>
        DEFAULT_BLOCKS_ORDER.includes(k as ResumeBlockKey)
    );

    for (const key of DEFAULT_BLOCKS_ORDER) {
        if (!valid.includes(key)) {
            valid.push(key);
        }
    }

    return valid;
}

export function normalizeResumeLanguage(raw: string | null | undefined): 'uk' | 'en' | 'pl' {
    const lower = (raw ?? 'uk').toLowerCase();
    if (lower === 'en' || lower === 'pl' || lower === 'uk') {
        return lower;
    }
    return 'uk';
}