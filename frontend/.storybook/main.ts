const config = {
    stories: ['../src/**/*.stories.@(ts|tsx)'],
    addons: [],
    framework: {
        name: '@storybook/nextjs-vite',
        options: {},
    },
    staticDirs: ['../public'],
};

export default config;