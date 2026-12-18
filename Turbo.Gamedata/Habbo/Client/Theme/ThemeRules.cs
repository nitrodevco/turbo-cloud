using System.Text.Json.Nodes;

namespace Turbo.Gamedata.Habbo.Client.Theme;

/// <summary>
/// The port's corrections to what the window manager library says of each themed component, per
/// component (by cascade key) and style: the fields where nitro-react draws a component other than
/// Flash does (<c>set</c>) or leaves one out (<c>unset</c>), the Flash window type when it is not the
/// default one (<c>element</c>), and what a variant cascades to its children over the derived
/// cascade. Which variants the theme has, and what each says, is the library's
/// (<see cref="ThemeVariants"/>): a style is named here only to correct it.
/// </summary>
internal static class ThemeRules
{
    /// <summary>The rules as a fresh JSON object.</summary>
    public static JsonObject Read() => JsonNode.Parse(JSON)!.AsObject();

    private const string JSON = """
        {
          "components": {
            "bubble": {
              "variants": {
                "7": {
                  "set": {
                    "layout": {
                      "minWidth": 27,
                      "minHeight": 38
                    }
                  }
                }
              },
              "cascade": {
                "0": {
                  "unset": [
                    "bubblePointerUp",
                    "bubblePointerDown",
                    "bubblePointerLeft",
                    "bubblePointerRight"
                  ]
                }
              }
            },
            "droplist": {
              "variants": {
                "0": {
                  "unset": [
                    "textStyle"
                  ]
                },
                "1": {
                  "unset": [
                    "textStyle"
                  ]
                }
              },
              "cascade": {
                "0": {
                  "unset": [
                    "region"
                  ]
                },
                "1": {
                  "unset": [
                    "region"
                  ]
                }
              }
            },
            "droplistItem": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "minWidth": 5,
                      "minHeight": 19
                    }
                  }
                },
                "1": {
                  "set": {
                    "layout": {
                      "minWidth": 5,
                      "minHeight": 19
                    }
                  }
                }
              }
            },
            "dropmenu": {
              "variants": {
                "0": {
                  "set": {
                    "listInset": {
                      "left": 6,
                      "top": 2,
                      "right": 6
                    }
                  }
                },
                "1": {
                  "set": {
                    "listInset": {
                      "left": 6,
                      "top": 2,
                      "right": 6
                    }
                  }
                },
                "3": {
                  "set": {
                    "layout": {
                      "minHeight": 23
                    },
                    "listInset": {
                      "left": 2,
                      "top": 2,
                      "right": 2
                    }
                  }
                },
                "100": {
                  "set": {
                    "listInset": {
                      "left": 6,
                      "top": 2,
                      "right": 6
                    }
                  }
                }
              },
              "cascade": {
                "0": {
                  "unset": [
                    "region"
                  ]
                },
                "1": {
                  "unset": [
                    "region"
                  ]
                },
                "3": {
                  "unset": [
                    "region"
                  ]
                },
                "100": {
                  "unset": [
                    "region"
                  ]
                }
              }
            },
            "dropmenuItem": {
              "variants": {
                "0": {
                  "unset": [
                    "layout.minWidth",
                    "layout.minHeight"
                  ]
                },
                "1": {
                  "unset": [
                    "layout.minWidth",
                    "layout.minHeight"
                  ]
                },
                "3": {
                  "unset": [
                    "layout.minWidth",
                    "layout.minHeight"
                  ]
                },
                "100": {
                  "unset": [
                    "layout.minWidth",
                    "layout.minHeight"
                  ]
                }
              }
            },
            "frame": {
              "cascade": {
                "1": {
                  "unset": [
                    "scaler"
                  ]
                },
                "2": {
                  "unset": [
                    "scaler"
                  ]
                },
                "3": {
                  "set": {
                    "tabContext": "3",
                    "tabContent": "3"
                  }
                },
                "4": {
                  "set": {
                    "tabContext": "3",
                    "tabContent": "3"
                  }
                },
                "7": {
                  "set": {
                    "tabContext": "3",
                    "tabContent": "3",
                    "scaler": "3"
                  },
                  "unset": [
                    "framePointerDown"
                  ]
                },
                "100": {
                  "unset": [
                    "closeButton",
                    "scaler"
                  ]
                },
                "101": {
                  "unset": [
                    "border",
                    "closeButton",
                    "scaler"
                  ]
                },
                "102": {
                  "unset": [
                    "border",
                    "closeButton",
                    "scaler"
                  ]
                },
                "103": {
                  "unset": [
                    "closeButton",
                    "scaler"
                  ]
                },
                "200": {
                  "unset": [
                    "closeButton",
                    "scaler"
                  ]
                }
              }
            },
            "scaler": {
              "variants": {
                "100": {
                  "set": {
                    "zIndex": 20
                  }
                }
              }
            },
            "tabButton": {
              "variants": {
                "3": {
                  "set": {
                    "layout": {
                      "paddingTop": 0,
                      "paddingBottom": 0,
                      "maxHeight": 32
                    }
                  },
                  "unset": [
                    "layout.minWidth"
                  ]
                }
              }
            },
            "tabContent": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "padding": 6,
                      "marginTop": 2
                    }
                  }
                },
                "1": {
                  "set": {
                    "layout": {
                      "padding": 6,
                      "marginTop": 2
                    }
                  }
                },
                "2": {
                  "set": {
                    "layout": {
                      "padding": 6
                    }
                  }
                },
                "3": {
                  "set": {
                    "layout": {
                      "paddingTop": 6,
                      "paddingLeft": 5,
                      "paddingRight": 5,
                      "paddingBottom": 2,
                      "marginTop": 2,
                      "minHeight": 15
                    }
                  }
                }
              }
            },
            "tabContext": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "minHeight": 22,
                      "maxHeight": 22,
                      "paddingLeft": 6,
                      "paddingRight": 6
                    }
                  },
                  "unset": [
                    "layout.minWidth"
                  ]
                },
                "3": {
                  "set": {
                    "layout": {
                      "paddingLeft": 8,
                      "paddingRight": 8
                    }
                  },
                  "unset": [
                    "layout.minWidth",
                    "layout.minHeight"
                  ]
                }
              },
              "cascade": {
                "0": {
                  "unset": [
                    "tabContent"
                  ]
                },
                "3": {
                  "set": {
                    "tabButton": "3"
                  },
                  "unset": [
                    "tabContent"
                  ]
                },
                "7": {
                  "set": {
                    "tabButton": "3"
                  }
                }
              }
            },
            "tooltip": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "flex": 1,
                      "justifyContent": "center",
                      "alignItems": "center"
                    }
                  },
                  "unset": [
                    "layout.paddingTop",
                    "layout.paddingBottom"
                  ]
                }
              }
            },
            "bubblePointerLeft": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "marginRight": -2
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                },
                "7": {
                  "set": {
                    "layout": {
                      "marginRight": -9
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                }
              }
            },
            "bubblePointerRight": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "marginLeft": -2
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                },
                "7": {
                  "set": {
                    "layout": {
                      "marginLeft": -9
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                }
              }
            },
            "bubblePointerUp": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "marginBottom": -3
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                },
                "7": {
                  "set": {
                    "layout": {
                      "marginBottom": -8
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                }
              }
            },
            "bubblePointerDown": {
              "variants": {
                "0": {
                  "set": {
                    "layout": {
                      "marginTop": -3
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                },
                "7": {
                  "set": {
                    "layout": {
                      "marginTop": -9
                    }
                  },
                  "note": "The port lays the pointer out in flow beside its bubble: this pulls it over the bubble's edge (and style 7's 6px transparent margin) where BubbleController.pointerOffset puts it."
                }
              }
            }
          }
        }
        """;
}
