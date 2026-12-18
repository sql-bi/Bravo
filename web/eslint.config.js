const tsParser = require("@typescript-eslint/parser");
const noUnsanitized = require("eslint-plugin-no-unsanitized");

// Markup reaches the page only through Html.toFragment(), so innerHTML and the other HTML sinks may take only literals.
const literalsOnly = { escape: { taggedTemplates: [], methods: [] } };

module.exports = [
    {
        ignores: ["dist/**", "wwwroot/**", "*.config.js"],
    },
    {
        files: ["**/*.ts"],
        languageOptions: {
            parser: tsParser,
        },
        linterOptions: {
            reportUnusedDisableDirectives: "error",
        },
        plugins: {
            "no-unsanitized": noUnsanitized,
        },
        rules: {
            "no-unsanitized/method": ["error", literalsOnly],
            "no-unsanitized/property": ["error", literalsOnly],
            "no-restricted-syntax": [
                "error",
                {
                    selector: ":not(TaggedTemplateExpression) > TemplateLiteral[expressions.length>0] > TemplateElement[value.raw=/<[!a-zA-Z]/]",
                    message: "Build markup with the html tag, which encodes the values you put into it.",
                },
                {
                    selector: ":not(TaggedTemplateExpression) > TemplateLiteral > CallExpression[callee.name='i18n'], BinaryExpression[operator='+'] > CallExpression[callee.name='i18n']",
                    message: "i18n() returns markup. Put it into an html template, or use i18nText() for text.",
                },
                {
                    selector: "ObjectExpression:has(> Property[key.name='autoColumns']):not(:has(> Property[key.name='autoColumnsDefinitions']))",
                    message: "Tabulator puts each key into its column's header as HTML. Set autoColumnsDefinitions to tabulatorTextColumns.",
                },
            ],
            "no-restricted-properties": [
                "error",
                {
                    object: "Html",
                    property: "trusted",
                    message: "Only the html tag and i18n() turn a string into Html.",
                },
            ],
        },
    },
    {
        files: ["helpers/html.ts", "model/i18n.ts"],
        rules: {
            "no-restricted-properties": "off",
        },
    },
];
