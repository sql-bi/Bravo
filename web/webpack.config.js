const path = require("path");

module.exports = (env, argv) => {
  // webpack-cli sets env.WEBPACK_SERVE only for "webpack serve". A build doesn't load dev-server.mjs, which
  // holds the webpack-dev-server options.
  const devServer = env.WEBPACK_SERVE ? require("./dev-server.mjs").default : undefined;

  return {
    entry: [
      "./main.ts",
      "./css/main.less"
    ],
    mode: argv.mode || "development",
    devServer: devServer,
    module: {
      rules: [
        {
          test: /\.tsx?$/,
          // ts-loader runs in transpile-only mode, so it compiles each file to JavaScript without type checking.
          // Type checking is a separate step, "npm run check", which every build script in package.json runs
          // before webpack. tsc checks the sources, the generated API client, and the unit tests as one project
          // (tsconfig.json). If ts-loader checked types, the unit tests, which aren't in the bundle, would still
          // need a tsc run, and that run would check the sources a second time.
          loader: 'ts-loader',
          options: {
            transpileOnly: true
          }
        },
        {
          // less-loader compiles the LESS sources to CSS, and webpack's built-in CSS support ("css/auto") writes
          // the result to css/main.css (output.cssFilename), so the stylesheet needs neither css-loader nor
          // mini-css-extract-plugin. "url: false" makes webpack leave every url() as written. The URLs are
          // relative to css/main.css and point to the fonts and images in wwwroot, which are static files, not
          // modules of the bundle.
          test: /\.less$/i,
          use: ["less-loader"],
          type: "css/auto",
          parser: {
            url: false
          }
        },
        {
          test: /\.js$/,
          extractSourceMap: true
        },
        {
          test: /\.m?js$/,
          resolve: {
            fullySpecified: false,
          },
        },
        
      ],
    },
    resolve: {
      extensions: ['.tsx', '.ts', '.js'],
    },
    output: {
      // Without --output-path the bundle goes to artifacts/web at the repository root, which git ignores.
      path: path.resolve(__dirname, "..", "artifacts", "web"),
      filename: "./js/main.js",
      cssFilename: "./css/[name].css"
    },
    watchOptions: {
      poll: true
    },
    performance: {
      hints: false
    },
    optimization: {
      // The stylesheet isn't minified, because the webpack 5.112.2 CSS minimizer breaks it. It turns
      // "background: #fff url(...)", in the rule for select elements, into "background:#fffurl(...)", without
      // the space between the color and the image. That declaration is invalid CSS, so the browser ignores it,
      // and the select elements lose their background image, which is their arrow. Before turning the
      // minimizer back on, compare the screenshots of the two bundles with "npm run screens"
      // (window-tests/screens.mts).
      //
      // An object here also sets optimization.minimize to true in every mode, so the JavaScript minimizer runs
      // on the development bundle as well as the release bundle.
      minimize: {
        css: false
      }
    }
  }
};